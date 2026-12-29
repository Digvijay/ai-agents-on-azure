#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package Azure.AI.Projects

// Lesson 06: a prompt agent definition, the function tool round trip, a claim the agent cannot
// back up, and (if Azure is configured) create, invoke and delete the agent.
// Run from this folder: dotnet run app.cs

using System.ClientModel;
using System.ClientModel.Primitives;
using System.Text.Json;
using AgentLab;
using Azure.AI.Extensions.OpenAI;
using Azure.AI.Projects;
using Azure.AI.Projects.Agents;
using Azure.Identity;
using OpenAI.Responses;

const string Instructions = "You are an operations assistant. Use tools to get facts. Be brief.";
var schema = BinaryData.FromString(
    """{"type":"object","properties":{"service":{"type":"string"}},"required":["service"],"additionalProperties":false}""");

FunctionTool HealthTool(bool strict) => ResponseTool.CreateFunctionTool(
    "get_service_health", schema, strict,
    "Get status, p95 latency and error rate for one service, for example 'checkout'.");

var endpoint = Setting("FOUNDRY_PROJECT_ENDPOINT");
var deployment = Setting("FOUNDRY_CHAT_MODEL");

// 1. A prompt agent is only this document: a model, instructions and tool descriptions.
var definition = new DeclarativeAgentDefinition(deployment ?? "gpt-5.4-mini")
{
    Instructions = Instructions,
    Tools = { HealthTool(strict: true) },
};
Console.WriteLine("Definition as sent to the service:");
Console.WriteLine(ModelReaderWriter.Write(definition).ToString());

// 2. The round trip, on the local model. The client keeps the history.
Console.WriteLine("\n--- Local round trip ---");
try
{
    var local = Lab.OpenAI().GetResponsesClient();

    // A new history for each conversation, kept here because the local server keeps none.
    Func<List<ResponseItem>, Task<ResponseResult>> LocalAgent()
    {
        List<ResponseItem> history = [];
        return async items =>
        {
            history.AddRange(items);
            var options = new CreateResponseOptions
            {
                Model = Lab.ChatModel,
                Instructions = Instructions,
                MaxOutputTokenCount = 200,
                Temperature = 0,
                Tools = { HealthTool(strict: false) }, // the local server has no strict mode
            };
            foreach (var item in history)
            {
                options.InputItems.Add(item);
            }

            ResponseResult response = await local.CreateResponseAsync(options);
            history.AddRange(response.OutputItems);
            return response;
        };
    }

    Console.WriteLine(await ToolLoop("Is the checkout service healthy?", LocalAgent()));

    // Words are not actions: this agent has no tool that restarts anything.
    Console.WriteLine("\n--- Asking for something it cannot do ---");
    Console.WriteLine(await ToolLoop("Restart the checkout service now.", LocalAgent()));
    Console.WriteLine($"Changes actually made: {OpsDesk.State["audit"]!.ToJsonString()}");
}
catch (Exception error) when (error is InvalidOperationException or ClientResultException or HttpRequestException or AggregateException)
{
    Console.WriteLine($"Local model not available: {error.Message}");
}

// 3. The same loop on Foundry Agent Service.
if (endpoint is null || deployment is null)
{
    Console.WriteLine("\nAzure: not configured (set FOUNDRY_PROJECT_ENDPOINT and FOUNDRY_CHAT_MODEL). Skipping the cloud part.");
    return;
}

const string AgentName = "opsdesk-lesson06-net";
var project = new AIProjectClient(new Uri(endpoint), new DefaultAzureCredential());
var admin = project.AgentAdministrationClient;
ProjectsAgentVersion agent = await admin.CreateAgentVersionAsync(AgentName, new ProjectsAgentVersionCreationOptions(definition));
Console.WriteLine($"\nCreated {agent.Name} version {agent.Version}");

var conversations = project.ProjectOpenAIClient.GetProjectConversationsClient();
string? conversationId = null;
try
{
    conversationId = (await conversations.CreateProjectConversationAsync()).Value.Id;
#pragma warning disable AAIP002 // the SDK marks this helper as experimental
    var responses = project.ProjectOpenAIClient.GetProjectResponsesClientForAgent(
        new AgentReference(agent.Name, agent.Version), conversationId);
#pragma warning restore AAIP002

    // The conversation holds the history, so only the new items are sent.
    Func<List<ResponseItem>, Task<ResponseResult>> respond = async items =>
    {
        var options = new CreateResponseOptions();
        foreach (var item in items)
        {
            options.InputItems.Add(item);
        }

        return await responses.CreateResponseAsync(options);
    };
    Console.WriteLine(await ToolLoop("Is the checkout service healthy?", respond));
    Console.WriteLine(await ToolLoop("Who owns it?", respond));
}
finally
{
    if (conversationId is not null)
    {
        await conversations.DeleteConversationAsync(conversationId);
    }

    await admin.DeleteAgentAsync(AgentName);
    Console.WriteLine("Cleaned up: conversation and agent deleted.");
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

// Tool calls are model output: check the name and arguments before running anything.
static string RunTool(string name, BinaryData arguments)
{
    try
    {
        using var args = JsonDocument.Parse(arguments.ToString());
        if (name == "get_service_health"
            && args.RootElement.TryGetProperty("service", out var service)
            && service.ValueKind == JsonValueKind.String)
        {
            return OpsDesk.GetServiceHealth(service.GetString()!);
        }

        return "Unknown tool or bad arguments.";
    }
    catch (JsonException error)
    {
        return $"Bad arguments: {error.Message}";
    }
}

static async Task<string> ToolLoop(
    string question, Func<List<ResponseItem>, Task<ResponseResult>> respond, int maxTurns = 4)
{
    List<ResponseItem> items = [ResponseItem.CreateUserMessageItem(question)];
    for (var turn = 0; turn < maxTurns; turn++)
    {
        var response = await respond(items);
        var calls = response.OutputItems.OfType<FunctionCallResponseItem>().ToList();
        if (calls.Count == 0)
        {
            return response.GetOutputText();
        }

        items = [];
        foreach (var call in calls)
        {
            var result = RunTool(call.FunctionName, call.FunctionArguments);
            Console.WriteLine($"  {call.FunctionName}({call.FunctionArguments}) -> {result}");
            items.Add(ResponseItem.CreateFunctionCallOutputItem(call.CallId, result));
        }
    }

    return "Stopped: too many turns.";
}
