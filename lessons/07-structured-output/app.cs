#:project ../../shared/dotnet/AgentLab/AgentLab.csproj

// Lesson 07: triage a ticket into a C# record, with validation and a bounded retry.
// Run from this folder: dotnet run app.cs

using System.ClientModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgentLab;
using Microsoft.Extensions.AI;

// The Responses API enforced the schema on the local server; Chat Completions did not in our tests.
var client = Lab.OpenAI().GetResponsesClient().AsIChatClient(Lab.ChatModel);
var services = OpsDesk.State["services"]!.AsObject().Select(s => s.Key).ToList();

// Describe the shape in the prompt as well. The schema alone is not reliable with a small model.
var instructions = $$"""
    You triage incident tickets. Reply with only a JSON object like
    {"evidence": "first sentence of the Notes, copied exactly", "service": "catalog", "severity": "sev3",
     "nextStep": "monitor", "summary": "one short sentence"}.
    service is one of {{string.Join(", ", services)}}. severity is sev1 (customers cannot pay or sign in, or a
    service is down), sev2 (a customer journey is degraded: error rate above 2% or p95 above 1000 ms) or sev3
    (minor or internal impact with a workaround); when two fit, choose the more severe.
    nextStep is investigate, escalate or monitor.
    """;

Console.WriteLine("\n--- A schema, but no description of it (Chat Completions) ---");
var ticket = OpsDesk.State["tickets"]!["INC-1042"]!;
var undescribed = await Lab.ChatClient().GetResponseAsync<Triage>(
    $"Triage this ticket.\nTitle: {ticket["title"]}\nNotes: {ticket["notes"]}",
    Lab.Options(60), useJsonSchemaResponseFormat: true);
Console.WriteLine($"{undescribed.FinishReason}: {undescribed.Text[..Math.Min(70, undescribed.Text.Length)]}");

foreach (var id in (string[])["INC-1042", "INC-1043"])
{
    Console.WriteLine($"\n--- {id} ---");
    var result = await Triage(id);
    Console.WriteLine(result?.ToString() ?? "Gave up: route to a person.");
}

Console.WriteLine("\n--- Valid shape, wrong facts ---");
var wrong = new Triage("The identity service is down.", "identity", Severity.sev1, NextStep.escalate, "Identity outage.");
Console.WriteLine(string.Join("; ", Check(wrong, OpsDesk.State["tickets"]!["INC-1042"]!.AsObject())));

async Task<Triage?> Triage(string ticketId, int maxAttempts = 3)
{
    var record = OpsDesk.State["tickets"]![ticketId]!.AsObject();
    List<ChatMessage> messages =
    [
        new(ChatRole.System, instructions),
        new(ChatRole.User, $"Title: {record["title"]}\nService: {record["service"]}\nNotes: {record["notes"]}"),
    ];

    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        ChatResponse<Triage> response;
        try
        {
            response = await client.GetResponseAsync<Triage>(messages, Lab.Options(300), useJsonSchemaResponseFormat: true);
        }
        catch (ClientResultException error) when (error.Message.Contains("content_filter"))
        {
            // On Azure, the default content filter rejects text that looks like an attack.
            Console.WriteLine("blocked by the Azure content filter before the model saw it");
            return null;
        }
        var problems = response.FinishReason == ChatFinishReason.Length
            ? ["the reply was cut off, be shorter"]
            : response.TryGetResult(out var triage) ? Check(triage, record) : ["the reply was not valid JSON for the schema"];
        if (problems.Count == 0)
        {
            Console.WriteLine($"attempt {attempt}: accepted");
            return response.Result;
        }

        Console.WriteLine($"attempt {attempt}: rejected: {string.Join("; ", problems)}");
        messages.AddRange(response.Messages);
        messages.Add(new(ChatRole.User, $"Rejected: {string.Join("; ", problems)}. Reply with corrected JSON only."));
    }

    return null;
}

// The schema fixes the shape. These checks compare the content with the system of record.
List<string> Check(Triage t, System.Text.Json.Nodes.JsonObject record)
{
    List<string> problems = [];
    if (string.IsNullOrWhiteSpace(t.Summary) || t.Summary.Length > 300)
    {
        problems.Add("summary must be between 1 and 300 characters");
    }

    if (t.Service != (string?)record["service"])
    {
        problems.Add($"service is '{t.Service}' but the ticket belongs to '{record["service"]}'");
    }

    if (!Enum.IsDefined(t.Severity) || !Enum.IsDefined(t.NextStep))
    {
        problems.Add("severity or nextStep is not an allowed value");
    }

    var evidence = Normalise(t.Evidence ?? "");
    if (evidence.Length == 0 || !Normalise($"{record["title"]} {record["notes"]}").Contains(evidence))
    {
        problems.Add("evidence must copy one sentence word for word, do not join or rephrase");
    }

    return problems;
}

static string Normalise(string text) =>
    string.Join(' ', text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.', '"', '\'');

public sealed record Triage(string Evidence, string Service, Severity Severity, NextStep NextStep, string Summary);

[JsonConverter(typeof(JsonStringEnumConverter<Severity>))]
public enum Severity { sev1, sev2, sev3 }

[JsonConverter(typeof(JsonStringEnumConverter<NextStep>))]
public enum NextStep { investigate, escalate, monitor }
