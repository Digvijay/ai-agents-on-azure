# 13. Workflows and multi-agent orchestration

[Previous: Patterns and planning](../12-patterns-planning/README.md) | [Course home](../../README.md) | [Next: Model Context Protocol](../14-mcp/README.md)

**Time:** 90 minutes | **Runs on:** free local model; hosting needs Azure | **You need:** lessons 05 and 12

**After this lesson you can** build a workflow that runs steps in parallel, waits for a person and
survives a restart, choose how several agents should cooperate, and decide whether you need more than
one agent at all.

## In plain words

A tram runs on rails. Every journey visits the same stops in the same order, waits at the same signals,
and you can say in advance where it will be. A taxi driver chooses the route while driving, which is
ideal for an address nobody planned for, and also how you end up somewhere unexpected.

Software agents can be organised both ways. With rails, your program fixes the order of steps and calls
a model only where judgement is needed. With a free driver, models decide who does what next. There is
also a middle way, like a driver who phones a colleague to ask about one closed road and then carries
on with the journey.

The rails are called a **workflow**. Most operations work wants one, because some steps, such as asking
a person before restarting a service, must never be skipped.

## Words you will meet

| Word | Meaning |
|---|---|
| Workflow | A fixed set of steps and routes between them, defined in code |
| Executor | One step in a workflow |
| Edge | A route from one step to the next |
| Superstep | One round in which every step that has something to do runs once |
| Checkpoint | A saved copy of a workflow's progress |
| Orchestration | A ready-made workflow that coordinates several agents |
| Handoff | One agent passing the conversation to another |
| Supervisor | An agent that calls other agents as tools |
| Idempotent | Safe to repeat: doing it twice has the same effect as once |

## The problem

Customers say checkout is slow. Your team's procedure is clear: read the ticket, check the health and
recent deployments of the service, form a diagnosis, and **ask a person before restarting anything**.

You could hand all of this to one agent with four tools. Sometimes it will follow the steps.
Sometimes it will skip the deployment check, restart before asking, or stop halfway. And if the person
who must approve is in a meeting, where does the half finished run live while everyone waits? If your
program restarts in the meantime, is the diagnosis lost and paid for twice?

On Azure, you write workflows with [Microsoft Agent Framework](https://learn.microsoft.com/agent-framework/concepts/workflows/)
(lesson 05) against models in **Microsoft Foundry**, and you can host them there as your own code. The
visual workflow designer in the Foundry portal
[was retired on December 1, 2026](https://learn.microsoft.com/azure/foundry/agents/concepts/workflow);
Microsoft points new work to Agent Framework.

## Graph workflows

A workflow is a **graph**: steps joined by routes. It has two kinds of parts.

- An **executor** is a step. It receives a message, does something and passes a message on. It can be
  ten lines of ordinary code, or it can call an agent.
- An **edge** carries messages from one executor to another, optionally only when a condition holds.

Here is the incident procedure.

![The incident workflow runs intake, then health and deployment checks in parallel, then a diagnosis that calls a model, then an approval gate or a report](images/incident-workflow.png)

An executor is a class with a method marked `@handler`. The framework looks at the type of the first
argument to decide which messages the step accepts, so this one takes a `dict` (a ticket):

```python
class CheckHealth(Executor):
    @handler
    async def run(self, ticket: dict, ctx: WorkflowContext[dict]) -> None:
        await ctx.send_message({"health": opsdesk.get_service_health(ticket["service"])})
```

`ctx` is the step's handle on the workflow. The type in square brackets, `WorkflowContext[dict]`,
declares what the step sends on. A step that produces a final answer declares a second type and calls
`ctx.yield_output(...)`.

The graph is declared once:

```python
WorkflowBuilder(name="incident", start_executor=intake, output_from=[gate, report], max_iterations=10)
    .add_fan_out_edges(intake, [health, deploys])
    .add_fan_in_edges([health, deploys], diagnose)
    .add_switch_case_edge_group(diagnose, [
        Case(condition=lambda finding: finding["status"] != "healthy", target=gate),
        Default(target=report)])
    .build()
```

`output_from` names the steps whose answers count as the workflow's result. `max_iterations` caps the
number of rounds, so a loop in the graph cannot run for ever.

**Fan-out** sends one message to several steps. **Fan-in** waits for all of them and then delivers the
results together. A **switch-case** edge picks one target using your condition. Notice what that
condition reads: `status`, which comes from the health system, not from the model's prose. Branch on
data you control.

The languages differ in one detail: in Python the fan-in target receives a list, while in .NET it
receives one message per source and collects them itself, as [app.cs](app.cs) does.

### Supersteps: how a workflow advances

The engine works in rounds called **supersteps**. Every step with a waiting message runs, and only when
all of them finish does the next round begin:

```text
superstep 1
   executor_invoked    intake
   executor_completed  intake
superstep 2
   executor_invoked    health
   executor_completed  health
   executor_invoked    deployments
   executor_completed  deployments
superstep 3
   executor_invoked    diagnose
   executor_completed  diagnose
superstep 4
   executor_invoked    approval
   executor_completed  approval
waiting for a person: Restart checkout? Diagnosis: The degradation of checkout service's health is
due to a change that lowered its database connection pool size from 100 to 20.
audit log: [] | 1 model calls, 193 input tokens, 29 output tokens
```

Four rounds, one model call, and nothing has changed in the world yet.

### Waiting for a person

The approval gate calls `ctx.request_info(...)`. The workflow stops, marked as idle with a pending
request, and hands the question to your application. When you send an answer, the method marked
`@response_handler` runs:

```python
@response_handler
async def answer(self, question: str, reply: str, ctx: WorkflowContext[None, str]) -> None:
    service = ctx.get_state("service")          # saved by the step that asked
    if reply.strip().lower() != "yes":
        await ctx.yield_output(f"Not approved. {service} was left as it is.")
        return
    opsdesk.restart_service(service)
```

Only an exact "yes" restarts. An empty string or "maybe" does not.

Read the diagnosis before you approve. In one .NET run of the same procedure, the model blamed the
release that added a gift card option, not the later change that shrank the connection pool. The
person at the gate is there to catch that, so **show the evidence next to the question**, not only the
model's conclusion.

### Checkpoints: surviving a restart

With **checkpoint storage** configured, the workflow saves its progress after each superstep: waiting
messages, shared data and open questions. The notebook builds a brand new workflow object, loads the
latest checkpoint and answers "yes":

```text
['Approved. Restarted checkout.']
audit log: [{'action': 'restart', 'service': 'checkout'}] | 0 model calls, 0 input tokens, 0 output tokens
```

Zero model calls. The diagnosis was in the checkpoint, so you did not wait or pay for it again.

### When a step fails

The notebook runs three steps, `collect`, `analyse` and `notify`, where `notify` fails the first time:

```text
failed: ticket system unavailable
checkpoint after superstep 0: waiting messages for ['internal:collect']
checkpoint after superstep 1: waiting messages for ['collect']
checkpoint after superstep 2: waiting messages for ['analyse']
```

Superstep 3 failed, so it left no checkpoint. Resuming from the last good one runs only `notify`:

![Collect and analyse each leave a checkpoint, notify fails and saves nothing, and resuming runs only notify](images/checkpoint-resume.png)

The framework did not retry for you: your code caught the exception and chose to resume. And a step
that failed **may have done half its work** first. If `notify` had sent the message and then crashed,
resuming would send it again. Make side effects **idempotent**, for example by recording a request id
and checking it before acting.

### A checkpoint belongs to its graph

Add a review step, then resume an old checkpoint:

```text
WorkflowCheckpointException: Workflow graph has changed since the checkpoint was created. Please
rebuild the original workflow before resuming.
```

This fails safely, but plan for it: keep the old version running until its open runs finish, clear
pending approvals before you deploy, or start new runs from your own saved business data.

### Two failures that raise no error

The next experiment sends two branches into a fan-in, and both write the same key in the **workflow
state**, a small shared store that steps read and write:

```text
   health reads back: written by health
   deployments reads back: written by deployments
outputs: ["joined ['health', 'deployments']; shared 'cause' is 'written by deployments'"] | state: IDLE
...
outputs: [] | state: IDLE
```

The first run shows that **the last write wins without a warning**: each branch saw only its own value
during the round. In the second run, one branch did not send its message. The fan-in waited for ever,
the workflow went quiet, and it reported no error and no output. Always check that the output you
expect exists, and give each branch its own state key.

## How agents share information

Steps and agents can pass information in several ways. Choose deliberately.

| Way | What the receiver gets | Watch out for |
|---|---|---|
| Message along an edge | What the sender chose to send | Facts left out are gone |
| Shared conversation | Everything said so far | Cost grows every turn; style and errors spread |
| Shared workflow state | Values by key | Two writers, stale values |
| Tool result (agent as a tool) | One answer to one task | The other agent sees only the task |
| Events | Progress for your application, such as `executor_completed` | They inform your code, not other agents |

## Orchestrations: several agents

[Orchestrations](https://learn.microsoft.com/agent-framework/workflows/orchestrations/) are
ready-made workflows for groups of agents.

| Pattern | Who decides the order | Good for |
|---|---|---|
| Sequential | Code | Draft then review, extract then format |
| Concurrent | Code | Independent opinions, parallel research |
| Group chat | A function you write, or a manager agent | Rounds of write and critique |
| Handoff | The agent that holds the conversation | Triage between specialists |
| Magentic | A manager agent that plans and replans | Open-ended tasks with no known path |

![Sequential passes work from one agent to the next, concurrent runs two agents at once and merges, group chat alternates two agents for six rounds](images/orchestration-patterns.png)

### Sequential: what gets passed on matters

An investigator lists facts about the payments service, then a writer is asked for a two sentence
customer update with no internal names. The writer returned the investigator's bullet list instead.
It received the whole conversation, ending in a long list, and the small model carried on in the same
style. Setting `chain_only_agent_responses=True` passes only the previous reply. Input tokens fell,
and the result got worse in a different way:

```text
- **Health**: Service remains healthy with a p95 latency of 220 ms and no errors detected.
```

The p95 latency is the time within which 95 percent of requests finish. The error rate is 0.2 percent,
so "no errors detected" is invented. **Each handover is a chance to lose or distort a fact.**

### Concurrent: less waiting, sometimes

Two reviewers get the same input at once and code merges their answers:

```text
sequential: 21.3s, 2 model calls, 309 input tokens, 111 output tokens
concurrent: 10.4s, 2 model calls, 257 input tokens, 105 output tokens
```

Times depend heavily on the machine and its load. Concurrent was faster in every run we made, and used
fewer input tokens because the second agent did not receive the first one's answer. A model service
that limits how many requests you may send at once can remove the gain. One reviewer also called a
0.2 percent error rate "high". Running agents side by side checks nobody's work.

### Group chat: the history is the cost

A writer and a critic alternate. A plain function picks the speaker and `max_rounds=6` stops them:

```text
1 writer (34 input tokens): "Due to system maintenance, the checkout process has been temporarily slowed down."
2 critic (53 input tokens): "Please be patient as we work on optimizing our checkout speed for better user experience."
...
6 critic (170 input tokens): "The checkout service is experiencing technical difficulties. ..."
6 model calls, 583 input tokens, 137 output tokens
```

- **The critic never criticised.** A role name does not guarantee a behaviour.
- **The first turn invented a cause.** Nobody mentioned maintenance. Sent to customers, that is a false
  statement from your company.
- **Input grows every turn,** because each agent reads everything said before.

### Handoff: a model picks the specialist

In a [handoff](https://learn.microsoft.com/agent-framework/workflows/orchestrations/handoff), each
agent gets a "transfer" tool for every agent it may pass to:

```python
desk = (HandoffBuilder(participants=[triage, health, comms], termination_condition=...)
        .with_start_agent(triage)
        .add_handoff(triage, [health, comms])
        .add_handoff(health, [triage])
        .add_handoff(comms, [triage])
        .build())
```

```text
User: Is the checkout service healthy?
   triage -> health
   health: The checkout service is currently degraded. It has an average response time of 2300
           milliseconds (ms) at the 95th percentile and an error rate of 4.2%. ...
   state: IDLE_WITH_PENDING_REQUESTS
User: Write an update for customers: checkout is slow.
   triage -> comms
   comms: ... we have implemented several improvements in our system to enhance efficiency. ...
```

The routing was right both times, and the second answer invented improvements nobody made. After a
specialist replies, the workflow waits for the user's next message. Each participating agent needs
`require_per_service_call_history_persistence=True`, or building the workflow fails.

### Magentic: a manager with a plan (optional depth)

[Magentic](https://learn.microsoft.com/agent-framework/workflows/orchestrations/magentic) orchestration
takes its name from Magentic-One, a multi-agent system from the AutoGen project. A manager agent keeps
a plan, chooses who acts next, tracks progress and replans when stuck. For example: "find out why
checkout is slow and propose a fix", with researchers for logs, deployments and runbooks, where nobody
knows the path in advance.

```python
workflow = MagenticBuilder(participants=[logs_agent, deploy_agent, runbook_agent],
                           manager_agent=manager, max_round_count=10, enable_plan_review=True).build()
```

`enable_plan_review` lets a person approve the plan before work starts. This lesson does not run it,
because it needs a capable model. Set round limits and judge it with an evaluation set (lesson 17).

### Competing answers and a judge (optional depth)

Another pattern runs several agents on the same task and lets a **judge** agent pick or merge the best.
A **debate** adds rounds in which they criticise each other first. Both can improve hard open
questions, and both multiply cost. A judge is a model too, and can prefer a confident wrong answer.
Use code to judge whenever a rule exists, and measure a judge against human choices before trusting it.

## Agent as a tool: the supervisor

The most common way to combine agents needs no orchestration. Offer an agent to another agent as a
tool (lesson 04), with `agent.as_tool()` in Python or `AsAIFunction()` in .NET. The calling agent is a
**supervisor** or manager; the called ones are workers. This shape is also called
**orchestrator-workers**.

```python
supervisor = Agent(client=client, instructions="You coordinate an operations team. ...",
                   tools=[analyst.as_tool(name="health_analyst", description="..."),
                          writer.as_tool(name="status_writer", description="...")])
```

Each worker starts with an **empty history**. It sees only the task text the supervisor writes, which
keeps its context small and its tools separate, and is also the trap:

![The supervisor holds the conversation and writes one task for each specialist, who sees only that task](images/agent-as-tool.png)

```text
supervisor calls health_analyst({'task': 'Get facts about checkout slowness'})
supervisor calls status_writer({'task': 'Draft a customer update based on the obtained facts'})
returned: The checkout service is currently degraded with an average p95 latency of 2300 milliseconds ...
returned: "Based on recent feedback and data analysis, we have seen an improvement in customer
satisfaction rates by 10% since our last update."
```

The supervisor asked for both **in the same reply**, so the writer was told to use "the obtained facts"
and received none. It invented a satisfaction figure. In the .NET run, the writer invented shorter
waiting times. Neither worker heard what the user had said earlier in the conversation.

The dependable fix is to do the handover in code, so the facts travel by construction:

```python
facts = (await analyst.run("Get facts about checkout slowness")).text
update = (await writer.run(f"Write the update using only these facts: {facts}")).text
```

This used 3 model calls and 827 input tokens against 5 calls and 1,711 for the supervisor. The update
now carried the real figures, although it still mentioned the internal team name. Use a supervisor when
which specialist is needed depends on the question; use code when you already know the order.

Two more limits of agent as a tool:

- A worker tool that needs **approval** cannot pause. The call fails with *"Use a workflow for
  interactive, delayed, or durable approval"*, and our supervisor then told the user to try again.
- The worker runs in **streaming** mode, so chat middleware that reads the finished result directly
  breaks. Check `context.stream` and use a result hook, as the notebook does.

## One agent or many?

The job *write a status update and name one risk*, in different designs:

| Design | Model calls | Input tokens | Output tokens |
|---|---|---|---|
| One agent | 1 | 129 | 101 |
| Sequential, two agents | 2 | 373 | 157 |
| Concurrent, two agents | 2 | 257 | 105 |
| Group chat, six turns | 6 | 583 | 137 |

The tasks differ a little, so read the shape, not the exact figures. Start with **one agent**, or a
workflow with one model step. Split when you have a concrete reason:

- Instructions or tool lists are so large that the model chooses badly.
- Steps need different permissions, for example only one agent may restart services.
- Parts need different models, or different teams own them.
- Independent parts can run in parallel and waiting time matters.

*"It mirrors our organisation chart"* is not a reason.

## Design guidance

- **If you can write the step as a function, write the function.** It is free, fast and testable.
- **Branch on data, not prose.**
- **Bound everything:** `max_iterations`, `max_rounds`, termination conditions.
- **Put approval before the side effect,** with the evidence the person needs.
- **Keep checkpoints private and load only your own.** They hold your data and drive what runs next.
- **Test the graph without a model,** replacing agent steps with fixed replies.

Two designs in this lesson added cost without adding value: a supervisor where the order was always
the same, which spent two extra calls and lost the facts, and a critic that never criticised.

## On Azure

The workflow code does not change with the model: set `MODEL_PROVIDER=foundry` (lesson 02) and the same
graph calls your Foundry deployment.

**Hosting.** Package a workflow as a [hosted agent](https://learn.microsoft.com/azure/foundry/agents/concepts/hosted-agents)
(lessons 06 and 21). A workflow whose first step accepts chat messages, as the orchestrations do, can be
presented as an agent:

```python
pipeline = SequentialBuilder(participants=[investigator, writer]).build().as_agent(name="pipeline")
reply = await pipeline.run("Checkout is slow.")
```

**State.** A file on one machine is lost when the work moves to another. Hosted agents keep each
session's home folder (`$HOME`) across restarts, and Foundry offers a key-value **state store** that
can hold checkpoints.

**Long waits and retries.** The [Durable Extension](https://learn.microsoft.com/agent-framework/hosting/durable-extension)
(preview packages) runs Agent Framework workflows on a durable task engine, which records each step so
that runs survive failures for days, on Azure Functions or your own hosts.

## Common mistakes

Most of what went wrong in this lesson raised **no error at all**, so checking for exceptions is not
enough. Check that the expected output exists, and check its facts against the source.

| What you see | Error raised? | Likely cause | Fix |
|---|---|---|---|
| The workflow ends with no output | No | A fan-in source never sent a message | Make every branch send something, even "nothing found" |
| A value written by one branch disappears | No | Two steps wrote the same state key | One key per writer |
| A specialist invents figures | No | Its task did not contain the facts | Pass facts in code, or require them in the task |
| A cause or an improvement nobody mentioned | No | A writing agent filled a gap | Give it the facts; check claims before sending |
| The supervisor says "try again" after a worker failed | Only inside the run | A worker tool needed approval | Use a workflow for approvals |
| `AttributeError` in middleware | As a tool failure | A worker's result is a stream | Handle `context.stream` |
| `Workflow graph has changed since the checkpoint was created` | Yes | You resumed with a different graph | Keep the old version until its runs finish |
| Handoff workflow fails to build | Yes | Agents lack per-call history persistence | Set `require_per_service_call_history_persistence=True` |
| A step runs twice after a failure | The first run did | No checkpoint recorded it as done | Make side effects idempotent |

## The desk so far

The operations desk now has a written incident procedure that runs checks in parallel, waits for a
person before restarting, and resumes after a crash. It can split work between specialists. It still
keeps its tools inside its own program, and cannot reach agents run by other teams: lessons 14 and 15.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells.

1. In section 2, predict which steps share a superstep.
2. In section 5, predict the output when a branch stays silent.
3. In section 10, read what each specialist received before reading what it wrote.

**.NET:** the incident graph with `RequestPort` for approval and a JSON checkpoint store, then
sequential, concurrent, group chat and an agent used as a tool:

```bash
cd lessons/13-workflows-multi-agent
dotnet run app.cs
```

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| Graph workflow | Predictable, testable paths | Only the paths you drew are handled |
| Model-driven routing | Handles variety you did not foresee | No promise about which path runs |
| Supervisor | Small separate contexts per specialist | Extra calls; facts lost at each handover |
| Checkpoints | Recovery and long waits | Storage, data protection, version planning |

A workflow is overkill for one question with one tool. A plain agent is enough until there are steps
that **must** happen, or a wait that must survive.

## Check yourself

**1. Which steps in the incident workflow use a model, and why only those?**

<details>
<summary>Answer</summary>

Only `diagnose`. Reading a ticket, calling health and deployment systems and branching on a status are
fixed operations, so code does them for free and cannot skip one. Turning evidence into a likely cause
needs judgement.

</details>

**2. A run waited overnight for approval and your service restarted. What is needed to continue?**

<details>
<summary>Answer</summary>

Durable checkpoint storage and the same graph. A new workflow object loads the checkpoint, the open
question is raised again and you send the answer. Finished supersteps, including the model call, do not
run again.

</details>

**3. A step sends an email and crashes before its superstep completes. What happens on resume?**

<details>
<summary>Answer</summary>

The step runs again, because no checkpoint recorded it, so the email is sent twice. Store a unique id
for each message and check it before sending.

</details>

**4. Your workflow finished without errors but produced nothing. What do you check?**

<details>
<summary>Answer</summary>

Whether every fan-in source actually sent a message, and whether a switch-case or condition routed to a
step that never yields output. Fail loudly in your application when the expected output is missing.

</details>

**5. A supervisor's writer invented a figure. Why, and what would you change?**

<details>
<summary>Answer</summary>

The writer saw only its task, which named facts without containing them, because both workers were
called at once. Do the handover in code, or call the analyst first and put its answer into the writer's
task. Then check the output against the source.

</details>

**6. Give one good and one bad reason to add a second agent.**

<details>
<summary>Answer</summary>

Good: a step needs different permissions, so only a small, tightly controlled agent can restart
services. Bad: the team has two roles, so the software should too.

</details>

## Key points

- Use a workflow when steps must happen in order or a wait must survive.
- Executors do the work, edges carry messages, supersteps are the rounds.
- Checkpoints save finished rounds. Resume repeats the unfinished one.
- A specialist used as a tool sees only the task you give it.
- Every handover can lose or invent facts, and every turn costs a call.
- One agent until you have a reason for two.

## Read more

- [Agent Framework workflows](https://learn.microsoft.com/agent-framework/concepts/workflows/)
- [Orchestrations](https://learn.microsoft.com/agent-framework/workflows/orchestrations/)
- [Checkpoints](https://learn.microsoft.com/agent-framework/workflows/checkpoints) and [human in the loop](https://learn.microsoft.com/agent-framework/workflows/human-in-the-loop)
- [Using an agent as a function tool](https://learn.microsoft.com/agent-framework/agents/tools/)
