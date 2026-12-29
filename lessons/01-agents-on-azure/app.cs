#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package Microsoft.Agents.AI

// Lesson 01: a fixed workflow, an agent loop written by hand, and the same agent
// with Microsoft Agent Framework. Run from this folder: dotnet run app.cs

using AgentLab;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

var client = Lab.ChatClient();
Console.WriteLine($"Provider: {(Lab.IsLocal ? "local" : "foundry")}, model: {Lab.ChatModel}");

const string Question = "Why is the checkout service slow?";

Console.WriteLine("\n--- Workflow: code picks the steps ---");
var facts = $"health: {OpsDesk.GetServiceHealth("checkout")}\ndeployments: {OpsDesk.GetRecentDeployments("checkout")}";
var summary = await client.GetResponseAsync(
    [
        new(ChatRole.System, "Explain the most likely cause in two sentences, using only the facts."),
        new(ChatRole.User, $"{Question}\n{facts}"),
    ],
    Lab.Options(200));
Console.WriteLine(summary.Text);

const string Instructions = "You are an operations assistant. Use tools to get facts. Be brief.";
AIFunction[] tools =
[
    AIFunctionFactory.Create(OpsDesk.GetServiceHealth, "get_service_health"),
    AIFunctionFactory.Create(OpsDesk.GetRecentDeployments, "get_recent_deployments"),
];
var options = Lab.Options(200);
options.Tools = [.. tools];

Console.WriteLine("\n--- Agent: the model picks the steps ---");
Console.WriteLine(await RunAgent($"{Question} Check health and recent deployments."));

// Compare this answer with the "turn" lines above it: there is no restart tool.
Console.WriteLine("\n--- Watch it fail: ask for something it cannot do ---");
Console.WriteLine(await RunAgent("Restart checkout."));
Console.WriteLine($"audit log: {OpsDesk.State["audit"]!.ToJsonString()}");

Console.WriteLine("\n--- The same agent with Microsoft Agent Framework ---");
var frameworkOptions = Lab.Options(200);
frameworkOptions.Instructions = Instructions;
frameworkOptions.Tools = [.. tools];
var agent = client
    .AsBuilder()
    .UseFunctionInvocation(configure: loop => loop.MaximumIterationsPerRequest = 4)
    .Build()
    .AsAIAgent(new ChatClientAgentOptions { Name = "opsdesk", ChatOptions = frameworkOptions });
var run = await agent.RunAsync($"{Question} Check health and recent deployments.");
foreach (var call in run.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>())
{
    Console.WriteLine($"called: {call.Name}");
}

Console.WriteLine(run.Text);

async Task<string> RunAgent(string goal, int maxTurns = 4)
{
    List<ChatMessage> memory = [new(ChatRole.System, Instructions), new(ChatRole.User, goal)];
    for (var turn = 1; turn <= maxTurns; turn++)
    {
        var response = await client.GetResponseAsync(memory, options);
        memory.AddRange(response.Messages);
        var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        if (calls.Count == 0)
        {
            return response.Text;
        }

        foreach (var call in calls)
        {
            var result = await RunTool(call);
            Console.WriteLine($"turn {turn}: {call.Name} -> {result[..Math.Min(result.Length, 100)]}");
            memory.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, result)]));
        }
    }

    return "Stopped: turn limit reached.";
}

// The name and arguments are model output, so failures are returned to the model as data.
async Task<string> RunTool(FunctionCallContent call)
{
    var tool = tools.FirstOrDefault(t => t.Name == call.Name);
    if (tool is null)
    {
        return $"Unknown tool {call.Name}";
    }

    try
    {
        var result = await tool.InvokeAsync(new AIFunctionArguments(call.Arguments));
        return result?.ToString() ?? "";
    }
    catch (Exception error)
    {
        return $"Tool failed: {error.Message}";
    }
}
