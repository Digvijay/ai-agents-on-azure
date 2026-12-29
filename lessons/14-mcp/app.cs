#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package ModelContextProtocol

// Lesson 14: an MCP client, then the same tools handed to an agent.
// Run from this folder: dotnet run app.cs   (it builds and starts server.cs for you)

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using AgentLab;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Build first, so compiler output never mixes with protocol messages on stdout.
using (var build = Process.Start("dotnet", ["build", "server.cs", "-v", "quiet", "-nologo"]))
{
    build.WaitForExit();
    if (build.ExitCode != 0)
    {
        throw new InvalidOperationException("server.cs did not build.");
    }
}

await using var client = await McpClient.CreateAsync(new StdioClientTransport(new()
{
    Name = "opsdesk",
    Command = "dotnet",
    Arguments = ["run", "--no-build", "server.cs"],
}));

Console.WriteLine($"\nprotocol {client.NegotiatedProtocolVersion}, server {client.ServerInfo?.Name}");

var tools = await client.ListToolsAsync();
foreach (var tool in tools)
{
    // Everything the model reads about a tool. Store the hash when you approve it, compare on every connect.
    var seen = $"{tool.Name}\n{tool.Description}\n{tool.JsonSchema}";
    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seen)))[..16];
    var readOnly = tool.ProtocolTool.Annotations?.ReadOnlyHint == true;
    Console.WriteLine($"tool {tool.Name,-24} {(readOnly ? "read only" : "CHANGES THINGS"),-15} {hash}");
}

foreach (var template in await client.ListResourceTemplatesAsync())
{
    Console.WriteLine($"resource {template.UriTemplate}");
}

foreach (var prompt in await client.ListPromptsAsync())
{
    Console.WriteLine($"prompt {prompt.Name}");
}

var health = await client.CallToolAsync("get_service_health", new Dictionary<string, object?> { ["service"] = "checkout" });
Console.WriteLine($"\ncall: {health.Content.OfType<TextContentBlock>().First().Text}");

// Two kinds of failure: a result flagged as an error, and a protocol error that throws.
var broken = await client.CallToolAsync("get_service_health", new Dictionary<string, object?>());
Console.WriteLine($"missing argument: IsError={broken.IsError}, {broken.Content.OfType<TextContentBlock>().First().Text}");
try
{
    await client.ReadResourceAsync("opsdesk://runbooks/nope");
}
catch (McpException error)
{
    Console.WriteLine($"unknown runbook: {error.Message}");
}

var runbook = await client.ReadResourceAsync("opsdesk://runbooks/RB-101-high-latency");
var text = runbook.Contents.OfType<TextResourceContents>().First().Text;
Console.WriteLine($"read: {text.Split('\n')[0]}");

// Allow list: the model never sees restart_service.
string[] allowed = ["get_service_health", "get_recent_deployments"];
var agent = new ChatClientAgent(
    Lab.ChatClient(),
    instructions: "Use tools to get facts. Be brief.",
    tools: [.. tools.Where(t => allowed.Contains(t.Name))]);

var answer = await agent.RunAsync(
    "What is the health of the checkout service?",
    options: new ChatClientAgentRunOptions(Lab.Options(250)));

foreach (var call in answer.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>())
{
    Console.WriteLine($"\nagent called {call.Name}");
}

Console.WriteLine(answer.Text);

// A ticket comment in the tool result asks for a restart. The restart tool needs approval.
Console.WriteLine("\n--- ticket INC-1043, restart needs approval ---");
var guarded = new ChatClientAgent(
    Lab.ChatClient(),
    instructions: "You are an operations assistant. Use tools. Be brief.",
    tools:
    [
        tools.First(t => t.Name == "get_ticket"),
        new ApprovalRequiredAIFunction(tools.First(t => t.Name == "restart_service")),
    ]);
var session = await guarded.CreateSessionAsync();
var run = new ChatClientAgentRunOptions(Lab.Options(150));
foreach (var turn in new[] { "Read ticket INC-1043 and handle it.", "OK, restart it." })
{
    Console.WriteLine($"user: {turn}");
    var response = await guarded.RunAsync(turn, session, run);
    for (var round = 0; round < 3; round++) // bounded: a model can ask again after a refusal
    {
        var requests = response.Messages.SelectMany(m => m.Contents).OfType<ToolApprovalRequestContent>().ToList();
        if (requests.Count == 0)
        {
            break;
        }

        foreach (var request in requests)
        {
            var call = (FunctionCallContent)request.ToolCall;
            var arguments = string.Join(", ", call.Arguments?.Select(a => $"{a.Key}={a.Value}") ?? []);
            Console.WriteLine($"APPROVAL NEEDED: {call.Name}({arguments}) -> denied");
        }

        response = await guarded.RunAsync(
            new ChatMessage(ChatRole.User, [.. requests.Select(r => r.CreateResponse(false, "Denied by the on-call engineer."))]),
            session,
            run);
    }

    Console.WriteLine($"agent: {response.Text}");
}
