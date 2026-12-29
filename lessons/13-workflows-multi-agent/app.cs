#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package Microsoft.Agents.AI
#:package Microsoft.Agents.AI.Workflows

// Lesson 13: a graph workflow with fan-out, fan-in, approval and checkpoint resume,
// then sequential, concurrent and group chat orchestration, and an agent used as a tool.
// Run from this folder: dotnet run app.cs

using System.Runtime.CompilerServices;
using AgentLab;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Checkpointing;
using Microsoft.Extensions.AI;

var meter = new Meter(Lab.ChatClient());

AIAgent Agent(string name, string instructions, int maxTokens = 150)
{
    var options = Lab.Options(maxTokens);
    options.Instructions = instructions;
    return meter.AsAIAgent(new ChatClientAgentOptions { Name = name, ChatOptions = options });
}

Workflow Build()
{
    ExecutorBinding intake = new Intake();
    ExecutorBinding health = new CheckHealth();
    ExecutorBinding deploys = new CheckDeployments();
    ExecutorBinding diagnose = new Diagnose(Agent("diagnoser", "Give the most likely cause of the problem in one sentence."));
    ExecutorBinding approval = RequestPort.Create<Finding, bool>("approval");
    ExecutorBinding apply = new Apply();
    ExecutorBinding report = new Report();

    return new WorkflowBuilder(intake)
        .AddFanOutEdge(intake, [health, deploys])
        .AddFanInBarrierEdge([health, deploys], diagnose)
        .AddEdge<Finding>(diagnose, approval, condition: f => f is not null && f.Status != "healthy")
        .AddEdge<Finding>(diagnose, report, condition: f => f is not null && f.Status == "healthy")
        .AddEdge(approval, apply)
        .WithOutputFrom(apply, report)
        .Build();
}

var folder = Directory.CreateDirectory("checkpoints");
using (var store = new FileSystemJsonCheckpointStore(folder))
{
    var checkpoints = CheckpointManager.CreateJson(store);

    Console.WriteLine("--- Run until approval is needed ---");
    CheckpointInfo? saved = null;
    await using (var run = await InProcessExecution.RunStreamingAsync(Build(), "INC-1042", checkpoints))
    {
        await foreach (var evt in run.WatchStreamAsync())
        {
            if (evt is RequestInfoEvent request && request.Request.TryGetDataAs<Finding>(out var finding))
            {
                Console.WriteLine($"Restart {finding.Service}? Diagnosis: {finding.Diagnosis}");
            }
            else if (evt is WorkflowErrorEvent error)
            {
                throw new InvalidOperationException("Workflow failed.", error.Exception);
            }
            else if (evt is SuperStepCompletedEvent { CompletionInfo: { HasPendingRequests: true } info })
            {
                saved = info.Checkpoint;
                break; // the process could now exit and resume tomorrow
            }
        }
    }
    Console.WriteLine($"Audit log: {OpsDesk.State["audit"]!.ToJsonString()} | {meter.Spent()}");

    Console.WriteLine("\n--- Resume a new workflow instance from the checkpoint ---");
    await using (var resumed = await InProcessExecution.ResumeStreamingAsync(Build(), saved!, checkpoints))
    {
        await foreach (var evt in resumed.WatchStreamAsync())
        {
            if (evt is RequestInfoEvent request)
            {
                Console.WriteLine("approval: yes");
                await resumed.SendResponseAsync(request.Request.CreateResponse(true));
            }
            else if (evt is WorkflowOutputEvent output)
            {
                Console.WriteLine(output.As<string>());
                break;
            }
            else if (evt is WorkflowErrorEvent error)
            {
                throw new InvalidOperationException("Workflow failed.", error.Exception);
            }
        }
    }
    Console.WriteLine($"Audit log: {OpsDesk.State["audit"]!.ToJsonString()} | {meter.Spent()}");
}
folder.Delete(recursive: true);

async Task<List<ChatMessage>> Orchestrate(Workflow workflow, string input)
{
    await using var run = await InProcessExecution.RunStreamingAsync(
        workflow, new List<ChatMessage> { new(ChatRole.User, input) });
    await run.TrySendMessageAsync(new TurnToken(emitEvents: false));
    await foreach (var evt in run.WatchStreamAsync())
    {
        if (evt is WorkflowOutputEvent output && output.Is<List<ChatMessage>>(out var messages))
        {
            return messages;
        }

        if (evt is WorkflowErrorEvent error)
        {
            throw new InvalidOperationException("Orchestration failed.", error.Exception);
        }
    }

    return [];
}

void Print(IEnumerable<ChatMessage> messages)
{
    foreach (var message in messages.Where(m => m.Role == ChatRole.Assistant && m.Text.Length > 0))
    {
        Console.WriteLine($"[{message.AuthorName}] {message.Text}");
    }
    Console.WriteLine(meter.Spent());
}

var facts = OpsDesk.GetServiceHealth("payments") + OpsDesk.GetRecentDeployments("payments");

Console.WriteLine("\n--- Sequential ---");
Print(await Orchestrate(
    AgentWorkflowBuilder.BuildSequential(
        Agent("investigator", "List the important facts about the service as short bullets."),
        Agent("writer", "Write a two sentence status update for customers. No internal names.")),
    facts));

Console.WriteLine("\n--- Concurrent ---");
Print(await Orchestrate(
    AgentWorkflowBuilder.BuildConcurrent(
        [
            Agent("reliability", "You are a reliability engineer. Name one risk in one sentence."),
            Agent("support", "You are a support lead. Name one customer impact in one sentence."),
        ],
        answers => [.. answers.Select(a => a[^1])]),
    facts));

Console.WriteLine("\n--- Group chat: code picks the speaker in turn ---");
Print(await Orchestrate(
    AgentWorkflowBuilder
        .CreateGroupChatBuilderWith(agents => new RoundRobinGroupChatManager(agents) { MaximumIterationCount = 4 })
        .AddParticipants(
            Agent("writer", "Write or improve a one sentence customer status update.", 80),
            Agent("critic", "Give one short criticism of the latest update.", 80))
        .Build(),
    "The checkout service is slow. Write a status update."));

Console.WriteLine("\n--- Agent as a tool: a specialist sees only the task it is given ---");
OpsDesk.Reset();
AIFunction AsTool(string name, string description, string instructions, params AITool[] tools)
{
    var options = Lab.Options(120);
    options.Instructions = instructions;
    options.Tools = tools.Length > 0 ? tools : null;
    return meter
        .AsAIAgent(new ChatClientAgentOptions { Name = name, ChatOptions = options })
        .AsBuilder()
        .Use(async (_, context, next, cancellationToken) =>
        {
            Console.WriteLine($"  {name} calls {context.Function.Name}");
            return await next(context, cancellationToken);
        })
        .Build()
        .AsAIFunction(new AIFunctionFactoryOptions { Name = name, Description = description });
}

var supervisorOptions = Lab.Options(200);
supervisorOptions.Instructions =
    "You coordinate an operations team. Ask health_analyst for facts, then ask status_writer for the customer update. Be brief.";
supervisorOptions.Tools =
[
    AsTool("health_analyst", "Finds health facts about a service.", "Use your tool and report the facts in one sentence.",
        AIFunctionFactory.Create(OpsDesk.GetServiceHealth, "get_service_health")),
    AsTool("status_writer", "Writes a customer status update from facts you give it.",
        "Write a one sentence customer status update. No internal names."),
];
var supervisor = meter
    .AsAIAgent(new ChatClientAgentOptions { Name = "supervisor", ChatOptions = supervisorOptions })
    .AsBuilder()
    .Use(async (_, context, next, cancellationToken) =>
    {
        Console.WriteLine($"  supervisor calls {context.Function.Name}({System.Text.Json.JsonSerializer.Serialize(context.Arguments)})");
        var result = await next(context, cancellationToken);
        Console.WriteLine($"  returned: {result}");
        return result;
    })
    .Build();
var answer = await supervisor.RunAsync("Customers say checkout is slow. Get the facts and draft a customer update.");
Console.WriteLine(answer.Text);
Console.WriteLine(meter.Spent());

record Ticket(string Id, string Service);

record Finding(string Service, string Status, string Diagnosis);

sealed class Intake() : Executor<string, Ticket>("intake")
{
    public override ValueTask<Ticket> HandleAsync(string ticketId, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        var service = (string?)OpsDesk.State["tickets"]![ticketId]!["service"];
        return ValueTask.FromResult(new Ticket(ticketId, service!));
    }
}

sealed class CheckHealth() : Executor<Ticket, string>("health")
{
    public override ValueTask<string> HandleAsync(Ticket ticket, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult($"health: {OpsDesk.GetServiceHealth(ticket.Service)} service: {ticket.Service}");
}

sealed class CheckDeployments() : Executor<Ticket, string>("deployments")
{
    public override ValueTask<string> HandleAsync(Ticket ticket, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult($"deployments: {OpsDesk.GetRecentDeployments(ticket.Service)}");
}

// The barrier delivers one message per source, so collect both before asking the model.
[SendsMessage(typeof(Finding))]
sealed class Diagnose(AIAgent writer) : Executor<string>("diagnose")
{
    private readonly List<string> facts = [];

    public override async ValueTask HandleAsync(string fact, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        facts.Add(fact);
        if (facts.Count < 2)
        {
            return;
        }

        var text = string.Join('\n', facts.Order(StringComparer.Ordinal));
        facts.Clear();
        var service = text[(text.LastIndexOf("service: ", StringComparison.Ordinal) + "service: ".Length)..].Trim();
        var status = (string?)OpsDesk.State["services"]![service]!["status"];
        var diagnosis = (await writer.RunAsync(text, cancellationToken: cancellationToken)).Text;

        await context.QueueStateUpdateAsync("service", service, scopeName: "incident", cancellationToken);
        await context.SendMessageAsync(new Finding(service, status!, diagnosis), cancellationToken: cancellationToken);
    }
}

sealed class Apply() : Executor<bool, string>("apply")
{
    public override async ValueTask<string> HandleAsync(bool approved, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        var service = await context.ReadStateAsync<string>("service", scopeName: "incident", cancellationToken);
        if (!approved)
        {
            return $"Not approved. {service} was left as it is.";
        }

        OpsDesk.RestartService(service!);
        return $"Approved. Restarted {service}.";
    }
}

sealed class Report() : Executor<Finding, string>("report")
{
    public override ValueTask<string> HandleAsync(Finding finding, IWorkflowContext context, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult($"{finding.Service} is healthy. No action needed.");
}

/// <summary>Counts model calls and tokens, the two things multi-agent designs multiply.</summary>
sealed class Meter(IChatClient inner) : DelegatingChatClient(inner)
{
    private long calls, input, output;

    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await base.GetResponseAsync(messages, options, cancellationToken);
        Add(response.Usage);
        return response;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref calls);
        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            foreach (var usage in update.Contents.OfType<UsageContent>())
            {
                Interlocked.Add(ref input, usage.Details.InputTokenCount ?? 0);
                Interlocked.Add(ref output, usage.Details.OutputTokenCount ?? 0);
            }

            yield return update;
        }
    }

    private void Add(UsageDetails? usage)
    {
        Interlocked.Increment(ref calls);
        Interlocked.Add(ref input, usage?.InputTokenCount ?? 0);
        Interlocked.Add(ref output, usage?.OutputTokenCount ?? 0);
    }

    public string Spent()
    {
        var text = $"cost: {calls} model calls, {input} input tokens, {output} output tokens";
        calls = input = output = 0;
        return text;
    }
}
