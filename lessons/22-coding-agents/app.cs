#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package GitHub.Copilot.SDK

// Lesson 22: test your agent instructions, then optionally drive the Copilot agent loop from .NET.
// Run from this folder: dotnet run app.cs

using System.ComponentModel;
using System.Text.RegularExpressions;
using AgentLab;
using GitHub.Copilot;
using GitHub.Copilot.Rpc;
using Microsoft.Extensions.AI;
#pragma warning disable GHCP001 // the Copilot SDK permission types are still marked experimental

var instructions = File.ReadAllText(Path.Combine(Lab.RepoRoot, "AGENTS.md"));
var question = "In this repository, which command runs the notebook of lesson 04? Answer with the command only.";
var client = Lab.ChatClient();

var without = await client.GetResponseAsync(question, Lab.Options(80));
var with = await client.GetResponseAsync(
    [new(ChatRole.System, "Follow these repository instructions.\n" + instructions), new(ChatRole.User, question)],
    Lab.Options(80));
Console.WriteLine($"Without AGENTS.md: {without.Text}\nWith AGENTS.md:    {with.Text}\n");

// Instructions rot. Fail loudly when they mention a file that no longer exists.
var missing = Regex.Matches(instructions, @"(?:scripts|lessons|shared|data)/[\w./-]+")
    .Select(m => m.Value.TrimEnd('.', '/'))
    .Where(p => !p.Contains("NN-") && !Path.Exists(Path.Combine(Lab.RepoRoot, p)))
    .Distinct()
    .ToList();
Console.WriteLine(missing.Count == 0 ? "AGENTS.md: all paths exist" : $"AGENTS.md: missing {string.Join(", ", missing)}");

Console.WriteLine("\n--- Optional: Copilot SDK ---");
try
{
    await using var copilot = new CopilotClient();
    await copilot.StartAsync();
    if (!(await copilot.GetAuthStatusAsync()).IsAuthenticated)
    {
        Console.WriteLine("Skipped: not signed in to GitHub Copilot.");
        return;
    }

    var health = CopilotTool.DefineTool(
        ([Description("Service name")] string service) => OpsDesk.GetServiceHealth(service),
        toolOptions: new CopilotToolOptions { SkipPermission = true },
        factoryOptions: new AIFunctionFactoryOptions { Name = "get_service_health" });

    await using var session = await copilot.CreateSessionAsync(new SessionConfig
    {
        Model = "auto",
        Tools = [health],
        WorkingDirectory = Directory.CreateTempSubdirectory().FullName,
        // Deny by default: shell, file writes and everything else are refused.
        OnPermissionRequest = (_, _) => Task.FromResult<PermissionDecision>(PermissionDecision.Reject()),
    });

    var reply = await session.SendAndWaitAsync(
        new MessageOptions { Prompt = "Is the checkout service healthy? Use the tool." },
        TimeSpan.FromMinutes(3));
    Console.WriteLine(reply?.Data.Content ?? "No reply.");
}
catch (Exception error) // no allowance, no network, or no Copilot access
{
    Console.WriteLine($"Skipped: Copilot is not available ({error.GetType().Name}: {error.Message})");
}
