#:sdk Microsoft.NET.Sdk.Web
#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package A2A
#:package A2A.AspNetCore

// Lesson 15: a remote runbook agent and its client, talking A2A over real HTTP.
// Run from this folder: dotnet run app.cs   (the servers stop when the program ends)

using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using A2A;
using A2A.AspNetCore;
using AgentLab;
using Microsoft.Extensions.AI;

var busy = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port).ToHashSet();
var port = Enumerable.Range(8110, 10).First(p => !busy.Contains(p));
var baseUrl = $"http://127.0.0.1:{port}";

// Two callers with their own secrets: your ops desk and another team.
var callers = new Dictionary<string, string>
{
    ["ops-desk"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),
    ["another-team"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),
};

// ---------- The remote agent ----------
var card = new AgentCard
{
    Name = "Runbook agent",
    Description = "Answers operations questions from the Contoso runbooks.",
    Version = "1.0.0",
    SupportedInterfaces = [new AgentInterface { Url = $"{baseUrl}/a2a", ProtocolBinding = "JSONRPC", ProtocolVersion = "1.0" }],
    Capabilities = new AgentCapabilities { Streaming = true },
    DefaultInputModes = ["text/plain"],
    DefaultOutputModes = ["text/plain"],
    Skills =
    [
        new AgentSkill
        {
            Id = "runbook-lookup",
            Name = "Runbook lookup",
            Description = "Finds the right runbook and summarises the next steps.",
            Tags = ["operations", "runbooks"],
        },
    ],
    SecuritySchemes = new() { ["bearer"] = new SecurityScheme { HttpAuthSecurityScheme = new() { Scheme = "Bearer" } } },
    SecurityRequirements = [new SecurityRequirement { Schemes = new() { ["bearer"] = new StringList() } }],
};

async Task<WebApplication> StartAgent(bool scopeTasksByCaller)
{
    var builder = WebApplication.CreateBuilder();
    builder.Logging.SetMinimumLevel(LogLevel.Critical);
    builder.Services.AddSingleton(Lab.ChatClient());
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddA2AAgent<RunbookAgent>(card);
    if (scopeTasksByCaller)
    {
        builder.Services.AddSingleton<ITaskStore, OwnedTaskStore>();
    }

    var app = builder.Build();
    app.Use(async (http, next) =>
    {
        var given = Encoding.UTF8.GetBytes(http.Request.Headers.Authorization.ToString());
        var caller = callers.FirstOrDefault(c =>
            CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes($"Bearer {c.Value}"))).Key;
        if (caller is not null)
        {
            http.User = new ClaimsPrincipal(new GenericIdentity(caller));
        }
        else if (!http.Request.Path.StartsWithSegments("/.well-known"))
        {
            http.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            return;
        }

        await next();
    });
    app.MapWellKnownAgentCard(card);
    app.MapA2A("/a2a");
    app.Urls.Add(baseUrl);
    await app.StartAsync();
    return app;
}

// ---------- The client ----------
HttpClient As(string caller)
{
    var web = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
    web.DefaultRequestHeaders.Authorization = new("Bearer", callers[caller]);
    return web;
}

static Message UserMessage(string text, string? taskId = null, string? contextId = null) => new()
{
    MessageId = Guid.NewGuid().ToString("N"),
    Role = Role.User,
    Parts = [Part.FromText(text)],
    TaskId = taskId,
    ContextId = contextId,
};

var shared = await StartAgent(scopeTasksByCaller: false);
using var web = As("ops-desk");

using var anonymous = await new HttpClient().PostAsync($"{baseUrl}/a2a", new StringContent("{}"));
Console.WriteLine($"without a token: {(int)anonymous.StatusCode}");

var found = await new A2ACardResolver(new Uri(baseUrl), web).GetAgentCardAsync();
Console.WriteLine($"found: {found.Name}, skills: {string.Join(", ", found.Skills.Select(s => s.Id))}");

// The card is data from the other side: check where it points before sending anything.
var endpoint = new Uri(found.SupportedInterfaces[0].Url);
if (endpoint.GetLeftPart(UriPartial.Authority) != baseUrl)
{
    throw new InvalidOperationException($"Unexpected endpoint in agent card: {endpoint}");
}

using var client = new A2AClient(endpoint, web);

async Task<(string TaskId, string ContextId, TaskState State)> Ask(string text, string? taskId = null, string? contextId = null)
{
    Console.WriteLine($"\n> {text}");
    var (id, context, state) = (taskId ?? "", contextId ?? "", TaskState.Unspecified);
    var request = new SendMessageRequest { Message = UserMessage(text, taskId, contextId) };
    await foreach (var update in client.SendStreamingMessageAsync(request))
    {
        switch (update.PayloadCase)
        {
            case StreamResponseCase.Task:
                (id, context, state) = (update.Task!.Id, update.Task.ContextId, update.Task.Status.State);
                Console.WriteLine($"[task] {state}");
                break;
            case StreamResponseCase.StatusUpdate:
                state = update.StatusUpdate!.Status.State;
                var note = update.StatusUpdate.Status.Message?.Parts.FirstOrDefault()?.Text;
                Console.WriteLine($"\n[status] {state} {note}");
                break;
            case StreamResponseCase.ArtifactUpdate:
                Console.Write(string.Concat(update.ArtifactUpdate!.Artifact.Parts.Select(p => p.Text)));
                break;
        }
    }

    return (id, context, state);
}

var first = await Ask("Checkout has high latency. What should I do first?");

var stored = await client.GetTaskAsync(new GetTaskRequest { Id = first.TaskId });
Console.WriteLine($"stored task: {stored.Status.State}, artifact: {stored.Artifacts?.FirstOrDefault()?.Name}");

var vague = await Ask("Please help me.");
if (vague.State == TaskState.InputRequired)
{
    await Ask("Customers see delayed notification emails.", vague.TaskId, vague.ContextId);
}

Console.WriteLine("\n--- wrong requests ---");
foreach (var (label, call) in new (string, Func<Task>)[]
{
    ("unknown task", () => client.GetTaskAsync(new GetTaskRequest { Id = "does-not-exist" })),
    ("message to a finished task", () => client.SendMessageAsync(new SendMessageRequest { Message = UserMessage("And then?", first.TaskId) })),
    ("cancel a finished task", () => client.CancelTaskAsync(new CancelTaskRequest { Id = first.TaskId })),
})
{
    try
    {
        await call();
        Console.WriteLine($"{label}: accepted");
    }
    catch (A2AException error)
    {
        Console.WriteLine($"{label}: {error.ErrorCode}, {error.Message}");
    }
}

// Who can read the task? Try it with the other team's token.
async Task TryAsAnotherTeam(string taskId)
{
    using var theirWeb = As("another-team");
    using var theirs = new A2AClient(endpoint, theirWeb);
    try
    {
        var task = await theirs.GetTaskAsync(new GetTaskRequest { Id = taskId });
        var text = string.Concat(task.Artifacts?.SelectMany(a => a.Parts).Select(p => p.Text) ?? []);
        Console.WriteLine($"another team READ your task: {text}");
    }
    catch (A2AException error)
    {
        Console.WriteLine($"another team: {error.ErrorCode}");
    }
}

Console.WriteLine("\n--- another caller, default task store ---");
await TryAsAnotherTeam(first.TaskId);
await shared.StopAsync();
await shared.DisposeAsync();

Console.WriteLine("\n--- another caller, tasks scoped by caller ---");
var owned = await StartAgent(scopeTasksByCaller: true);
var mine = await Ask("A certificate check fails with TLS errors.");
Console.WriteLine($"you: {(await client.GetTaskAsync(new GetTaskRequest { Id = mine.TaskId })).Status.State}");
await TryAsAnotherTeam(mine.TaskId);
await owned.StopAsync();
await owned.DisposeAsync();

sealed class RunbookAgent(IChatClient chat) : IAgentHandler
{
    public async Task ExecuteAsync(RequestContext context, AgentEventQueue eventQueue, CancellationToken cancellationToken)
    {
        var updater = new TaskUpdater(eventQueue, context.TaskId, context.ContextId);
        if (!context.IsContinuation)
        {
            await updater.SubmitAsync(cancellationToken);
        }

        await updater.StartWorkAsync(cancellationToken: cancellationToken);

        var question = context.UserText ?? "";
        question = question[..Math.Min(question.Length, 1000)];
        var runbooks = OpsDesk.SearchRunbooks(question);
        if (runbooks.Length == 0)
        {
            await updater.RequireInputAsync(
                new Message
                {
                    MessageId = Guid.NewGuid().ToString("N"),
                    Role = Role.Agent,
                    Parts = [Part.FromText("Which symptom do you see? For example: high latency, certificate errors or delayed emails.")],
                },
                cancellationToken);
            return;
        }

        var (artifactId, name) = ($"{context.TaskId}-answer", runbooks.Split('\n')[0]);
        var (held, started) = ("", false);

        async Task Send(string text, bool last)
        {
            await updater.AddArtifactAsync(
                [Part.FromText(text)], artifactId, name, lastChunk: last, append: started, cancellationToken: cancellationToken);
            started = true;
        }

        // One chunk is held back so that the final one can be marked as last.
        var prompt = $"Answer only from these runbooks, in at most three short sentences.\n{runbooks}\n\nQuestion: {question}";
        await foreach (var update in chat.GetStreamingResponseAsync(prompt, Lab.Options(150), cancellationToken))
        {
            if (update.Text.Length == 0)
            {
                continue;
            }

            if (held.Length > 0)
            {
                await Send(held, last: false);
            }

            held = update.Text;
        }

        await Send(held.Length > 0 ? held : "No answer.", last: true);
        await updater.CompleteAsync(cancellationToken: cancellationToken);
    }

    public async Task CancelAsync(RequestContext context, AgentEventQueue eventQueue, CancellationToken cancellationToken) =>
        await new TaskUpdater(eventQueue, context.TaskId, context.ContextId).CancelAsync(cancellationToken);
}

// ITaskStore has no notion of callers, so remember who created each task and hide it from everyone else.
sealed class OwnedTaskStore(IHttpContextAccessor http) : ITaskStore
{
    private readonly InMemoryTaskStore inner = new();
    private readonly ConcurrentDictionary<string, string> owners = new();

    private string? Caller => http.HttpContext?.User.Identity?.Name;

    private bool Mine(string taskId) => owners.TryGetValue(taskId, out var owner) && owner == Caller;

    public async Task<AgentTask?> GetTaskAsync(string taskId, CancellationToken cancellationToken) =>
        Mine(taskId) ? await inner.GetTaskAsync(taskId, cancellationToken) : null;

    public async Task SaveTaskAsync(string taskId, AgentTask task, CancellationToken cancellationToken)
    {
        if (Caller is { } caller)
        {
            owners.TryAdd(taskId, caller);
        }

        await inner.SaveTaskAsync(taskId, task, cancellationToken);
    }

    public async Task DeleteTaskAsync(string taskId, CancellationToken cancellationToken)
    {
        if (Mine(taskId))
        {
            await inner.DeleteTaskAsync(taskId, cancellationToken);
            owners.TryRemove(taskId, out _);
        }
    }

    // Filtering one page of the shared list would break paging, so this sample does not offer listing.
    public Task<ListTasksResponse> ListTasksAsync(ListTasksRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new ListTasksResponse { Tasks = [] });
}
