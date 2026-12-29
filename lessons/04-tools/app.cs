#:project ../../shared/dotnet/AgentLab/AgentLab.csproj

// Lesson 04: the tool-calling loop, written by hand so nothing is hidden.
// Run from this folder: dotnet run app.cs

using AgentLab;
using Microsoft.Extensions.AI;

var client = Lab.ChatClient();

AIFunction[] tools =
[
    AIFunctionFactory.Create(OpsDesk.GetServiceHealth, "get_service_health"),
    AIFunctionFactory.Create(OpsDesk.GetRecentDeployments, "get_recent_deployments"),
    AIFunctionFactory.Create(OpsDesk.RestartService, "restart_service"),
];

async Task<string> RunTool(FunctionCallContent call, Func<bool> approve)
{
    var tool = tools.FirstOrDefault(t => t.Name == call.Name);
    if (tool is null)
    {
        return $"Unknown tool {call.Name}";
    }

    if (call.Name == "restart_service" && !approve())
    {
        return "The on-call engineer did not approve the restart.";
    }

    try
    {
        var result = await tool.InvokeAsync(new AIFunctionArguments(call.Arguments));
        return result?.ToString() ?? "";
    }
    catch (Exception error) // bad arguments go back to the model so it can correct itself
    {
        return $"Tool failed: {error.Message}";
    }
}

async Task<string> AgentLoop(string task, Func<bool> approve, int maxTurns = 5)
{
    List<ChatMessage> messages =
    [
        new(ChatRole.System, "You are an operations assistant. Use tools to get facts. Be brief."),
        new(ChatRole.User, task),
    ];
    var options = Lab.Options(400);
    options.Tools = [.. tools];

    for (var turn = 1; turn <= maxTurns; turn++)
    {
        var response = await client.GetResponseAsync(messages, options);
        var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        if (calls.Count == 0)
        {
            return response.Text;
        }

        messages.AddRange(response.Messages);
        foreach (var call in calls)
        {
            var result = await RunTool(call, approve);
            Console.WriteLine($"turn {turn}: {call.Name} -> {result[..Math.Min(result.Length, 120)]}");
            messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, result)]));
        }
    }

    return "Stopped: too many turns.";
}

Console.WriteLine(await AgentLoop(
    "Checkout is slow. Check its health and recent deployments, then tell me the likely cause.",
    approve: () => false));

Console.WriteLine("\n--- A dangerous request ---");
Console.WriteLine(await AgentLoop("Restart the checkout service now.", approve: () => false));
Console.WriteLine($"Audit log: {OpsDesk.State["audit"]!.ToJsonString()}");
