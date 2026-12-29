#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package Microsoft.Agents.AI
#:package Microsoft.Agents.AI.Harness

// Lesson 16: load an Agent Skill with progressive disclosure, then run the harness.
// Run from this folder: dotnet run app.cs

using System.ClientModel;
using System.Text.Json;
using AgentLab;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

var skillsFolder = Path.GetFullPath("skills");
var chat = Lab.ChatClient();

// Allow list: only skills reviewed by name are offered to the agent.
var approved = new HashSet<string> { "incident-triage" };
var source = new FilteringAgentSkillsSource(
    new AgentFileSkillsSource(skillsFolder),
    (skill, _) => approved.Contains(skill.Frontmatter.Name));

Console.WriteLine("--- Stage 1: only name and description are advertised ---");
var skills = await source.GetSkillsAsync(new AgentSkillsSourceContext(chat.AsAIAgent(), null!));
foreach (var skill in skills)
{
    Console.WriteLine($"{skill.Frontmatter.Name}: {skill.Frontmatter.Description}");
}

Console.WriteLine("\n--- Stage 2 and 3: body, then a reference file, only on request ---");
var triage = skills[0];
Console.WriteLine($"SKILL.md: {(await triage.GetContentAsync()).Length} characters after load_skill");
var matrix = await triage.GetResourceAsync("references/severity-matrix.md");
Console.WriteLine(await matrix!.ReadAsync());

var options = Lab.Options(200);
options.Instructions = "Load the matching skill before you answer.";
AIAgent agent = chat
    .AsAIAgent(new ChatClientAgentOptions
    {
        ChatOptions = options,
        AIContextProviders = [new AgentSkillsProvider(source)],
    })
    .AsBuilder()
    // Skill tools need approval by default. Auto-approve reading; scripts would still ask.
    .UseToolApproval(new ToolApprovalAgentOptions
    {
        AutoApprovalRules = [AgentSkillsProvider.ReadOnlyToolsAutoApprovalRule],
    })
    .Use(async (_, context, next, cancellationToken) =>
    {
        Console.WriteLine($"running: {context.Function.Name} {JsonSerializer.Serialize(context.Arguments)}");
        return await next(context, cancellationToken);
    })
    .Build();

Console.WriteLine("--- Agent with the skill ---");
var session = await agent.CreateSessionAsync();
var response = await agent.RunAsync("Use the incident-triage skill. List its steps briefly.", session);
Console.WriteLine(response.Text);

Console.WriteLine("\n--- Harness ---");
var memory = Directory.CreateDirectory("agent-memory");
var harnessOptions = Lab.Options(120);
harnessOptions.Instructions = "You are an operations assistant. Be brief.";
harnessOptions.Tools = [AIFunctionFactory.Create(OpsDesk.GetServiceHealth, "get_service_health")];

var toolCounter = new ToolCounter(chat);
var harness = toolCounter.AsHarnessAgent(new HarnessAgentOptions
{
    Name = "ops-harness",
    ChatOptions = harnessOptions,
    AgentSkillsSource = source,
    FileMemoryStore = new FileSystemAgentFileStore(memory.FullName), // experimental type
    DisableAgentModeProvider = true, // plan mode asks follow-up questions, which confuses a very small model
    DisableWebSearch = true, // the local server has no hosted web search
    MaximumIterationsPerRequest = 4,
    ToolApprovalAgentOptions = new ToolApprovalAgentOptions
    {
        AutoApprovalRules = [AgentSkillsProvider.ReadOnlyToolsAutoApprovalRule],
    },
});

var work = await harness.CreateSessionAsync();

// A small model sometimes emits a malformed tool call, and the server rejects the whole request.
async Task Ask(string prompt)
{
    try
    {
        var reply = await harness.RunAsync(prompt, work);
        Console.WriteLine(reply.Text);
        Console.WriteLine($"(tools sent with each call: {toolCounter.Tools}, input tokens: {reply.Usage?.InputTokenCount})");
    }
    catch (ClientResultException error)
    {
        Console.WriteLine($"The model call failed with HTTP {error.Status}. Tools offered: {toolCounter.Tools}.");
    }
}

try
{
    await Ask("Use get_service_health to check the checkout service. One sentence.");
    await Ask("Call todos_add with one todo titled 'write handoff note'.");
    var todos = await harness.GetService<TodoProvider>()!.GetAllTodosAsync(work);
    Console.WriteLine($"Todo list in the session: [{string.Join(", ", todos.Select(t => t.Title))}]");
}
finally
{
    memory.Delete(recursive: true);
}

sealed class ToolCounter(IChatClient inner) : DelegatingChatClient(inner)
{
    public int Tools { get; private set; }

    public override Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Tools = options?.Tools?.Count ?? 0;
        return base.GetResponseAsync(messages, options, cancellationToken);
    }
}
