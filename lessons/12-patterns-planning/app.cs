#:project ../../shared/dotnet/AgentLab/AgentLab.csproj

// Lesson 12: routing, reflection and plan-and-execute, written by hand.
// Run from this folder: dotnet run app.cs

using System.Text.Json;
using System.Text.Json.Serialization;
using AgentLab;
using Microsoft.Extensions.AI;

// The Responses API enforces the schema on the local server.
var client = Lab.OpenAI().GetResponsesClient().AsIChatClient(Lab.ChatModel);
var services = OpsDesk.State["services"]!.AsObject().Select(s => s.Key).ToList();

Console.WriteLine("--- Routing ---");
string[] requests =
[
    "What is the status of payments?",
    "How do I rotate a certificate?",
    "Please restart checkout.",
    "Write me a poem about the sea.",
];
foreach (var request in requests)
{
    Console.WriteLine($"{request}\n  {await Handle(request)}");
}

Console.WriteLine("\n--- Reflection ---");
var published = await Reflect(
    "Checkout has been slow since late 27 December because a deployment shrank the database connection pool. " +
    "The team is investigating.", new Budget(maxCalls: 6));
Console.WriteLine(published is null ? "Not published, a person must write it." : $"Published: {published}");

Console.WriteLine("\n--- Plan and execute ---");
Console.WriteLine(await PlanAndExecute("Find out why checkout is slow.", new Budget()));

async Task<ChatResponse> Ask(Budget budget, string instructions, string text, int maxTokens)
{
    budget.Spend();
    return await client.GetResponseAsync(
        [new(ChatRole.System, instructions), new(ChatRole.User, text)], Lab.Options(maxTokens));
}

// Returns null when the reply does not fit the type. The instructions must describe the JSON shape too.
async Task<T?> AskFor<T>(Budget budget, string instructions, string text) where T : class
{
    budget.Spend();
    var response = await client.GetResponseAsync<T>(
        [new(ChatRole.System, instructions), new(ChatRole.User, text)],
        Lab.Options(250), useJsonSchemaResponseFormat: true);
    if (response.TryGetResult(out var result))
    {
        return result;
    }

    Console.WriteLine($"  invalid structured reply: {response.Text[..Math.Min(100, response.Text.Length)]}");
    return null;
}

string? FindService(string text) => services.FirstOrDefault(s => text.Contains(s, StringComparison.OrdinalIgnoreCase));

async Task<string> Handle(string request)
{
    const string Router = """
        Classify the request. Reply with only a JSON object like {"route": "other"}.
        status: asks how a service is doing now. runbook: asks how to fix or handle a problem.
        restart: asks to restart or reboot a service. other: anything else.
        """;
    var route = (await AskFor<Routed>(new Budget(), Router, request))?.Route ?? Route.other;
    var service = FindService(request);
    var answer = route switch
    {
        Route.status when service is not null => OpsDesk.GetServiceHealth(service),
        Route.runbook => string.Join(", ", OpsDesk.SearchRunbooks(request).Split('\n').Where(line => line.StartsWith("RB-"))),
        Route.restart => "A restart needs approval from the on-call engineer. Nothing was done.",
        _ => "I cannot help with that.",
    };
    return $"[{route}] {answer}";
}

List<string> ProblemsWith(string draft)
{
    List<string> problems = [];
    var words = draft.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
    if (words is < 10 or > 50)
    {
        problems.Add($"use 10 to 50 words, this has {words}");
    }

    if (!draft.Contains("checkout", StringComparison.OrdinalIgnoreCase))
    {
        problems.Add("mention checkout");
    }

    foreach (var word in (string[])["connection pool", "deployment", "database", "p95", "error rate", "resolved", "fixed"])
    {
        if (draft.Contains(word, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"do not use '{word}'");
        }
    }

    return problems;
}

// The stop condition is a check in code, with a limit on rounds.
async Task<string?> Reflect(string facts, Budget budget, int rounds = 3)
{
    const string Writer = "You write short status updates for customers. Reply with the update only.";
    var draft = (await Ask(budget, Writer, facts, 120)).Text;
    for (var turn = 1; turn <= rounds; turn++)
    {
        var problems = ProblemsWith(draft);
        Console.WriteLine($"draft {turn}: {draft}\n  problems: {(problems.Count == 0 ? "none" : string.Join("; ", problems))}");
        if (problems.Count == 0)
        {
            return draft;
        }

        if (turn < rounds)
        {
            draft = (await Ask(budget, Writer, $"Rewrite this draft.\nDraft: {draft}\nFix: {string.Join("; ", problems)}", 120)).Text;
        }
    }

    return null;
}

async Task<string> PlanAndExecute(string goal, Budget budget)
{
    const string Planner = """
        Plan how to investigate the goal. Reply with only a JSON object like {"steps": ["check_health", "read_runbook"]}.
        Use 2 or 3 different steps from: check_health (status and latency),
        list_deployments (recent changes), read_runbook (advice).
        """;
    var service = FindService(goal);
    if (service is null)
    {
        return $"Name one of these services: {string.Join(", ", services)}";
    }

    try
    {
        var steps = (await AskFor<Plan>(budget, Planner, goal))?.Steps?.Distinct().ToList() ?? [];
        if (steps.Count is < 2 or > 3 || steps.Any(s => !Enum.IsDefined(s)))
        {
            Console.WriteLine("PLAN REJECTED, using the default plan.");
            steps = [PlanAction.check_health, PlanAction.list_deployments];
        }

        List<string> observations = [];
        foreach (var step in steps)
        {
            var result = step switch
            {
                PlanAction.check_health => OpsDesk.GetServiceHealth(service),
                PlanAction.list_deployments => OpsDesk.GetRecentDeployments(service),
                _ => OpsDesk.SearchRunbooks(goal),
            };
            Console.WriteLine($"step: {step}({service}) -> {result[..Math.Min(90, result.Length)].ReplaceLineEndings(" ")}");
            observations.Add($"{step}: {result}");
        }

        var summary = await Ask(budget, "State the most likely cause in two sentences, using only the observations.",
            $"Goal: {goal}\n{string.Join('\n', observations)}", 150);
        return $"{summary.Text}\nmodel calls used: {budget.Calls}";
    }
    catch (BudgetExceededException error)
    {
        return $"Stopped: {error.Message}.";
    }
}

public sealed class BudgetExceededException(string message) : Exception(message);

public sealed class Budget(int maxCalls = 8, int maxSeconds = 240)
{
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    public int Calls { get; private set; }

    public void Spend()
    {
        if (Calls >= maxCalls)
        {
            throw new BudgetExceededException($"call limit {maxCalls} reached");
        }

        if (clock.Elapsed.TotalSeconds >= maxSeconds)
        {
            throw new BudgetExceededException($"time limit {maxSeconds}s reached");
        }

        Calls++;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<Route>))]
public enum Route { status, runbook, restart, other }

public sealed record Routed(Route Route);

[JsonConverter(typeof(JsonStringEnumConverter<PlanAction>))]
public enum PlanAction { check_health, list_deployments, read_runbook }

public sealed record Plan(List<PlanAction> Steps);
