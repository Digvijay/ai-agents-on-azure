#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package OpenTelemetry
#:package OpenTelemetry.Exporter.Console

// Lesson 18: trace an agent run with OpenTelemetry and read what happened.
// Run from this folder: dotnet run app.cs              (no prompts or results recorded)
//                       dotnet run app.cs -- --content (records them: development only)

using System.Diagnostics;
using System.Diagnostics.Metrics;
using AgentLab;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

const string Source = "OpsDesk.Lesson18";
const string AgentSource = "OpsDesk.Lesson18.Agent";
var captureContent = args.Contains("--content");
var finished = new List<Activity>();

// Token counts and latency are also metrics. A MeterListener is enough to see them locally.
var totals = new SortedDictionary<string, (int Count, double Sum)>();
using var meters = new MeterListener
{
    InstrumentPublished = (instrument, listener) =>
    {
        if (instrument.Meter.Name is Source or AgentSource)
        {
            listener.EnableMeasurementEvents(instrument);
        }
    },
};

void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
{
    var kind = tags.ToArray().FirstOrDefault(t => t.Key == "gen_ai.token.type").Value;
    var layer = instrument.Meter.Name == AgentSource ? "agent" : "model";
    var key = $"{layer,-6} {instrument.Name} {kind}";
    var (count, sum) = totals.GetValueOrDefault(key);
    totals[key] = (count + 1, sum + value);
}

meters.SetMeasurementEventCallback<int>((i, v, tags, _) => Record(i, v, tags));
meters.SetMeasurementEventCallback<double>((i, v, tags, _) => Record(i, v, tags));
meters.Start();

using var ownSource = new ActivitySource(Source);
using var tracing = Sdk.CreateTracerProviderBuilder()
    .SetResourceBuilder(ResourceBuilder.CreateDefault().AddService("opsdesk-agent"))
    .AddSource(Source, AgentSource)
    .AddProcessor(new ScrubErrors(captureContent)) // processors run in order, so this one goes first
    .AddProcessor(new Collect(finished))
    .AddConsoleExporter() // in production, swap this for your backend's exporter
    .Build();

string GetDeployLog(string service) => throw new TimeoutException("Deployment system did not answer for bob@contoso.com.");

AIFunction[] tools =
[
    AIFunctionFactory.Create(OpsDesk.GetServiceHealth, "get_service_health"),
    AIFunctionFactory.Create(GetDeployLog, "get_deploy_log", "Get the deployment log of one service."),
];

// Instrument both layers: the model client (chat and tool spans) and the agent (invoke_agent span).
var client = Lab.ChatClient().AsBuilder()
    .UseOpenTelemetry(sourceName: Source, configure: c => c.EnableSensitiveData = captureContent)
    .Build();
var agent = new ChatClientAgent(client, instructions: "Use tools to get facts. Be brief.", name: "desk", tools: [.. tools])
    .AsBuilder()
    .UseOpenTelemetry(sourceName: AgentSource, configure: c => c.EnableSensitiveData = captureContent)
    .Build();

using (var ticket = ownSource.StartActivity("handle ticket"))
{
    ticket?.SetTag("app.ticket.id", "INC-1042");
    var answer = await agent.RunAsync(
        "Get the deployment log of checkout.",
        options: new ChatClientAgentRunOptions(Lab.Options(200)));
    Console.WriteLine($"\nanswer: {answer.Text}");
}

// A second bad run: no tools and a tight token limit.
using (var ticket = ownSource.StartActivity("handle ticket (cut off)"))
{
    var writer = new ChatClientAgent(client, instructions: "Be brief.", name: "writer")
        .AsBuilder()
        .UseOpenTelemetry(sourceName: AgentSource, configure: c => c.EnableSensitiveData = captureContent)
        .Build();
    var answer = await writer.RunAsync(
        "Explain three possible causes of high checkout latency.",
        options: new ChatClientAgentRunOptions(Lab.Options(30)));
    Console.WriteLine($"\ncut answer: {answer.Text}");
}

tracing.ForceFlush();

Console.WriteLine("\n--- trace ---");
var ids = finished.Select(a => a.SpanId).ToHashSet();
void Show(ActivitySpanId? parent, int depth)
{
    var level = finished.Where(a => ids.Contains(a.ParentSpanId) ? a.ParentSpanId == parent : parent is null);
    foreach (var span in level.OrderBy(a => a.StartTimeUtc))
    {
        var line = $"{new string(' ', depth * 2)}{span.DisplayName}".PadRight(56) + $"{span.Duration.TotalSeconds,6:F2}s";
        if (span.GetTagItem("gen_ai.usage.input_tokens") is { } input)
        {
            line += $"  tokens in={input} out={span.GetTagItem("gen_ai.usage.output_tokens")}";
        }

        if (span.DisplayName.StartsWith("chat ") && span.GetTagItem("gen_ai.response.finish_reasons") is { } reasons)
        {
            line += $"  {(reasons is IEnumerable<string> list ? string.Join(",", list) : reasons)}";
        }

        if (span.Status == ActivityStatusCode.Error)
        {
            line += $"  ERROR {span.GetTagItem("error.type")}";
        }

        Console.WriteLine(line);
        Show(span.SpanId, depth + 1);
    }
}

Show(null, 0);

Console.WriteLine("\n--- metrics (read one layer: adding both counts every token twice) ---");
foreach (var (name, (count, sum)) in totals)
{
    Console.WriteLine($"{name,-56} count={count} sum={sum:F2}");
}

var leaked = finished.Any(a =>
    $"{a.StatusDescription} {string.Join(' ', a.TagObjects.Select(t => t.Value))} {string.Join(' ', a.Events.SelectMany(e => e.Tags).Select(t => t.Value))}"
        .Contains("bob@contoso.com"));
Console.WriteLine($"\nemail address from the exception found in telemetry: {leaked}");

sealed class Collect(List<Activity> finished) : BaseProcessor<Activity>
{
    public override void OnEnd(Activity activity) => finished.Add(activity);
}

// The .NET instrumentation copies exception messages into the span status even with content capture off.
sealed class ScrubErrors(bool captureContent) : BaseProcessor<Activity>
{
    public override void OnEnd(Activity activity)
    {
        if (!captureContent && activity.Status == ActivityStatusCode.Error)
        {
            activity.SetStatus(ActivityStatusCode.Error); // keeps the status, drops the message
        }
    }
}
