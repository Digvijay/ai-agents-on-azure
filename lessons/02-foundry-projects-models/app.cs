#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package Azure.AI.Projects

// Lesson 02: one request and its token bill, two failures worth recognising, retirement dates,
// and (if Azure is configured) the deployments in your Foundry project.
// Run from this folder: dotnet run app.cs

using System.ClientModel;
using AgentLab;
using Azure.AI.Projects;
using Azure.Identity;
using Microsoft.Extensions.AI;

var endpoint = Setting("FOUNDRY_PROJECT_ENDPOINT");
foreach (var name in new[] { "FOUNDRY_BASE_URL", "FOUNDRY_CHAT_MODEL", "FOUNDRY_PROJECT_ENDPOINT" })
{
    Console.WriteLine($"{name,-26} {(Setting(name) is null ? "not configured" : "set")}");
}

// 1. Same code, local or Foundry: MODEL_PROVIDER in .env decides.
try
{
    Console.WriteLine($"\nProvider: {(Lab.IsLocal ? "local" : "foundry")}, model: {Lab.ChatModel}");
    var response = await Lab.ChatClient().GetResponseAsync(
        "In one sentence, what is a model deployment?", Lab.Options(80));
    Console.WriteLine(response.Text);

    var input = response.Usage?.InputTokenCount ?? 0;
    var output = response.Usage?.OutputTokenCount ?? 0;
    // Made-up round prices per million tokens. Replace them with the current pricing page.
    const double PriceIn = 1.0, PriceOut = 4.0;
    var monthly = (input * PriceIn + output * PriceOut) / 1_000_000 * 10_000 * 30;
    Console.WriteLine($"Tokens: {input} in, {output} out. At 10,000 requests a day: {monthly:F2} currency units a month.");

    // Too little room: the reply is cut off and nothing throws.
    var cut = await Lab.ChatClient().GetResponseAsync("In one sentence, what is a model deployment?", Lab.Options(8));
    Console.WriteLine($"\nWith 8 output tokens: \"{cut.Text}\" (finish reason: {cut.FinishReason})");

    // A name that is not deployed. With Foundry this means a typo or a missing deployment.
    try
    {
        await Lab.OpenAI().GetChatClient("no-such-deployment").CompleteChatAsync("Hi");
    }
    catch (ClientResultException error)
    {
        Console.WriteLine($"Asking for 'no-such-deployment': HTTP {error.Status}");
    }
}
catch (Exception error) when (error is InvalidOperationException or ClientResultException or HttpRequestException or AggregateException)
{
    Console.WriteLine($"Model not available: {error.Message}");
}

// 2. Retirement dates: a snapshot from 28 December 2026. Check the live schedule.
Console.WriteLine();
foreach (var (model, retires) in new[]
         {
             ("gpt-4.1-mini", new DateOnly(2027, 4, 14)),
             ("gpt-5.4-mini", new DateOnly(2027, 9, 21)),
             ("text-embedding-3-small", new DateOnly(2028, 2, 9)),
         })
{
    var days = retires.DayNumber - DateOnly.FromDateTime(DateTime.Today).DayNumber;
    Console.WriteLine($"{model,-24} retires {retires:yyyy-MM-dd} in {days} days{(days < 180 ? "  <-- plan the move" : "")}");
}

// 3. What is deployed in the project (keyless).
if (endpoint is null)
{
    Console.WriteLine("\nAzure: not configured (set FOUNDRY_PROJECT_ENDPOINT). Skipping the deployment list.");
    return;
}

var project = new AIProjectClient(new Uri(endpoint), new DefaultAzureCredential());
Console.WriteLine("\nDeployments:");
await foreach (var deployment in project.Deployments.GetDeploymentsAsync())
{
    if (deployment is ModelDeployment model)
    {
        Console.WriteLine($"  {model.Name,-28} {model.ModelName} {model.ModelVersion} {model.Sku.Name} capacity {model.Sku.Capacity}");
    }
}

static string? Setting(string name)
{
    try
    {
        return Lab.Require(name);
    }
    catch (InvalidOperationException)
    {
        return null;
    }
}
