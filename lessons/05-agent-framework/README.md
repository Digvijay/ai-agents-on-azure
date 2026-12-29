# 05. Microsoft Agent Framework

[Previous: Tools and function calling](../04-tools/README.md) | [Course home](../../README.md) | [Next: Foundry Agent Service](../06-foundry-agent-service/README.md)

**Time:** 75 to 90 minutes | **Runs on:** free local model; the Foundry section needs Azure | **You need:** lesson 04

**After this lesson you can** build an agent with Microsoft Agent Framework in Python or .NET,
explain what happens inside one `run` call, keep a conversation, get typed data back, and put your own
code between the model and your systems with middleware and approval.

## In plain words

Picture a live radio programme. The presenter does the talking, but a producer makes the show work.
The producer puts the right script in front of the presenter, keeps a running log of what has already
been said, plays the recordings the presenter calls for, listens for anything that should not go out,
and, before a serious allegation is broadcast, gets a clear yes from the editor.

A model is the presenter. It produces the words and asks for actions. An **agent framework** is the
producer. It gives the model its instructions and tools, keeps the conversation, carries out the
requested actions, lets your own checks sit in the path, and stops to ask a person when an action is
serious. You still decide what the programme is about and what its rules are. You no longer do the
producing by hand.

## Words you will meet

| Word | Meaning |
|---|---|
| Framework | A library that runs the common machinery, so you write only your parts |
| Agent | A model with instructions and tools, run in a loop |
| Chat client | The object that sends requests to a particular model service |
| Session | The stored history of one conversation |
| Middleware | Your function that runs around a step and can change or stop it |
| Approval | A pause in which a person allows or refuses a tool call |
| Structured output | A reply shaped as named fields instead of free text |
| Streaming | Receiving the reply in pieces while it is being written |

## The problem

In lesson 04 you wrote the tool loop yourself, in about thirty lines. Now your team wants more. The
agent must remember the conversation. Answers should appear as they are written. Code needs a severity
it can act on, not a paragraph. Every tool call must be logged, and a restart must wait for a person,
who may answer tomorrow.

None of these is hard alone. Together they are a few hundred lines of plumbing that every agent needs,
that is easy to get subtly wrong, and that you would rather not maintain.

[Microsoft Agent Framework](https://learn.microsoft.com/agent-framework/overview/) is Microsoft's
open-source software development kit (SDK) for that plumbing, in Python and .NET. It is the
code-first way to build agents on
**Microsoft Foundry**: your program uses models deployed in a Foundry project, and the same code can
later run as a hosted agent inside Foundry. It succeeds two earlier Microsoft projects, Semantic
Kernel and AutoGen, with migration guides for
[Semantic Kernel](https://learn.microsoft.com/agent-framework/migration-guide/from-semantic-kernel/)
and [AutoGen](https://learn.microsoft.com/agent-framework/migration-guide/from-autogen/).

Everything in this lesson runs free on the local model. Moving to Foundry changes how the model is
reached, not how the agent is written.

## What happens inside one run

You call `run` once. The agent adds its instructions, its tool descriptions and the conversation so
far, and calls the model. If the model asks for a tool, the request passes your checks, the tool runs,
and the result goes back for another model call. When the model answers in text, `run` returns.

![A run passes through agent middleware, the agent and chat middleware to the model, and tool calls come back through an approval gate and function middleware to the tool](images/agent-run.png)

That is the loop from lesson 04, with fixed places where your code can watch, change or stop what
flows through.

## The building blocks

| Block | What it is for | Python | .NET |
|---|---|---|---|
| Chat client | The connection to a model | `agentlab.chat_client()` | `Lab.ChatClient()` |
| Agent | Instructions plus tools plus a client | `Agent(...)` | `chatClient.AsAIAgent(...)` |
| Function tool | Something the model may ask for | a typed function, or `@tool` | `AIFunctionFactory.Create` |
| Session | One conversation | `AgentSession` | `AgentSession` |
| Context provider | Adds knowledge or tools to each request | `context_providers=[...]` | `AIContextProviders` |
| Middleware | Your code around runs and calls | `@agent_middleware` and others | `agent.AsBuilder().Use(...)` |
| Approval | A person decides before a tool runs | `@tool(approval_mode="always_require")` | `ApprovalRequiredAIFunction` |

A **chat client** hides which service you talk to. In this course the shared helpers create it, so
`MODEL_PROVIDER=local` or `foundry` in `.env` switches the model without code changes. Context providers
appear again with memory (lesson 08) and skills (lesson 16).

## Your first agent

In lesson 04 you typed a JSON schema for `get_service_health`. Here you hand over the function:

```python
agent = Agent(
    client=chat_client(function_invocation_configuration={"max_iterations": 4}),
    name="ops",
    instructions="You are an operations assistant. Use tools to get facts. Answer in two sentences.",
    tools=[opsdesk.get_service_health, opsdesk.get_recent_deployments],
    default_options=options(300),
)
response = await agent.run("Is the checkout service healthy?")
print(response.text)
```

Two settings need a word. `function_invocation_configuration` configures the framework's tool loop;
here it allows at most four trips to the model per run. `options(300)` is this course's helper for
generation settings: a reply of at most 300 tokens (on a Foundry model it allows more, because
reasoning models spend tokens on thinking). A **token** is the unit a model reads and bills in, a few
characters of text (lesson 03).

The framework reads the function name, docstring and type hints and builds what the model sees:

```json
{
 "properties": { "service": { "title": "Service", "type": "string" } },
 "required": ["service"],
 "title": "get_service_health_input",
 "type": "object"
}
```

So your docstring and parameter names are part of the prompt. Everything lesson 04 said about naming
tools still applies, and renaming a function can now change behaviour.

The reply from the local model:

```text
The checkout service is currently degraded with a p95 latency of 2300 ms and an error rate of
4.2%. The owner of this service is team-orders.
```

The **p95 latency** is the time within which 95 percent of requests finish, so here one request in
twenty takes longer than 2.3 seconds.

### Look inside the loop

A framework that hides the loop is only safe if you can still see it. **Chat middleware** runs around
every model call. The notebook uses one to print what goes out and what comes back:

```text
-> sending 1 messages: ['user']
<- 341 input tokens, finish=tool_calls, tool calls=['get_service_health']
-> sending 3 messages: ['user', 'assistant', 'tool']
<- 423 input tokens, finish=stop, tool calls=[]
```

The first call sends your question and the model asks for a tool. The second sends the question, the
model's request and the tool result. One question cost two calls and 764 input tokens. When an agent
behaves strangely, start here.

## Sessions: the memory of one conversation

A model keeps nothing between calls, and an `Agent` object keeps nothing between runs. To hold a
conversation you create a **session** and pass it to every run:

```python
session = agent.create_session()
await agent.run("I am investigating the checkout service.", session=session)
await agent.run("Which service am I investigating?", session=session)
```

With the session, the second answer is *"The service you are investigating is named 'checkout'."*
Without one it is *"Please specify which service you would like to investigate."*

The session stores the messages, and the framework **sends all of them again** on every call:

![Input tokens per model call rise from 342 to 644 over four questions in one conversation](images/session-growth.png)

The fourth question, *"What did I say first?"*, sends eleven messages to get one sentence back. Long
conversations get slower and dearer, and eventually exceed the **context window**, the most text one
call can hold. Lesson 08 covers trimming, summarising and longer-term memory.

The same run shows a mistake worth noticing. After reading `"owner": "team-orders"`, the model said
*"The issue seems to be related to team-orders."* The data says who owns the service, not what caused
the problem.

A web application saves the session between requests, with `session.to_dict()` and
`AgentSession.from_dict()` (`SerializeSessionAsync` in .NET). The saved text holds every message and
**every tool result**, so protect it like the data it contains, keep one session per user and
conversation, and never load one that a client could have edited.

## Streaming

With `stream=True` (`RunStreamingAsync` in .NET) you receive the reply in pieces as the model writes it:

```python
async for update in agent.run(question, stream=True):
    print(update.text, end="")
```

One measured run on a laptop, for a three sentence answer:

```text
without streaming: first text after 13.2s
with streaming:    first text after 3.2s, finished after 13.3s (100 chunks)
```

Your timings will differ, but the shape will not: streaming changes **when the reader sees the first
words**, not when the answer is complete. It also shows text before you could check it, so do not
stream a reply that must be validated or filtered first.

## Structured output

Suppose the next step is code: page someone if the severity is `sev1`. The course's severity matrix
has three levels:

| Level | Condition |
|---|---|
| `sev1` | Customers cannot pay or sign in, or a service is down |
| `sev2` | A customer journey is degraded: error rate above 2% or p95 above 1000 ms |
| `sev3` | Minor or internal impact with a workaround |

Code cannot reliably read a paragraph, so you ask for an object, as a class:

```python
class Triage(BaseModel):
    service: str
    severity: Literal["sev1", "sev2", "sev3"]
    summary: str

reply = await triager.run(report, options={"response_format": Triage})
triage = reply.value      # a Triage object, or a validation error
```

Some model services force the reply to match the class. **The local server used here does not.** With
the vague instruction *"Triage the report."* it returned `'-100'`, which failed validation. Describe the
shape in the instructions as well, and every reply in our run parsed. Then read the values:

```text
Customers cannot pay. Checkout requests time out.
   service='checkout' severity='sev3' ...
The product catalog page shows one outdated thumbnail.
   service='catalog' severity='sev1' ...
Nobody can sign in.
   service='notifications' severity='sev3' ...
```

All valid, all wrong in a way that matters. **A schema checks shape, never truth.** Check what code can
check, such as whether the service exists, and measure accuracy before a model's severity triggers
anything expensive (lesson 17). [Lesson 07](../07-structured-output/README.md) covers structured output
in depth.

## When a tool fails

The framework catches an exception from a tool and sends the model a short error as the tool result,
so the run continues. Here a tool raises `ConnectionError` with internal details in its message:

```text
the model was told: Error: Function failed.
the model answered: There is no on-call engineer assigned to checkouts at this time.
```

The first line is a good default: the internal address and token stayed out of the prompt. The second
is **false**, and confidently so. Nobody knows whether an engineer is assigned; the lookup failed. The
.NET app reproduces the same mistake.

The model works only with what it is told, so tell it what the failure means:

```python
def get_oncall_engineer(service: str) -> str:
    """Get the name of the on-call engineer for a service."""
    return ("ERROR: the paging system is unreachable, so who is on call is UNKNOWN. "
            "Tell the user to check the rota.")
```

The answer then said the information could not be retrieved and pointed to the roster. Clumsy, but
true. In a real tool, catch the exception, log the details for yourself, and return what is unknown
and what to do next. The `include_detailed_errors` setting sends raw exception text to the model, which
can leak secrets.

## Middleware: your code in the path

**Middleware** is a function that wraps a step. It can read or change things before calling
`call_next()`, and read or change the result after. If it never calls `call_next()`, the step does not
happen. There are three layers:

| Layer | Wraps | Typical use |
|---|---|---|
| Agent middleware | a whole run | log requests, reject bad input, time the run |
| Chat middleware | each model call | count tokens, redact personal data, trace |
| Function middleware | each tool call | permissions, argument checks, audit |

A guard that only lets known service names through:

```python
@function_middleware
async def guard(context: FunctionInvocationContext, call_next):
    service = str(context.arguments.get("service", "")).strip().lower()
    if service not in opsdesk.list_services():
        context.result = f"Blocked: unknown service. Known: {opsdesk.list_services()}"
        return                       # the tool does not run
    await call_next()
```

```text
[run] guarded-ops: Check the health of the service 'billing-db'.
[guard] blocked get_service_health('billing-db')
[run] done
```

A guard is ordinary code, so test it like ordinary code. The notebook calls it with the argument
`payroll; drop table`, without any model, and it blocks.

One trap: in a streaming run, chat middleware does not get a finished result, only a stream. Check
`context.stream` and attach a result hook, as [lesson 13](../13-workflows-multi-agent/README.md) does.

## Approval: a person in the loop

A guard decides by rule. Some actions need a person:

```python
@tool(approval_mode="always_require")
def restart_service(service: str) -> dict:
    """Restart a service. This is disruptive."""
    return opsdesk.restart_service(service)
```

When the model asks for a restart, the run **ends** without executing anything and returns a request.
Your application shows it to someone, and their answer goes back in a second run:

```python
result = await restarter.run("Restart the checkout service now.", session=session)
for request in result.user_input_requests:
    answer = request.to_function_approval_response(approved=False)
    result = await restarter.run(Message("user", [answer]), session=session)
```

![Approval takes two runs: the first returns a request without running the tool, a person decides, and the second run in the same session carries the answer](images/approval-round-trip.png)

Nothing waits in memory between the runs, so the person can take a day if you store the session.

```text
approval needed: restart_service({"service":"checkout"}) -> no
the model said: I'm sorry, but I can't proceed because you've stopped me from restarting services. ...
audit log: []

approval needed: restart_service({"service":"checkout"}) -> yes
the model said: The checkout service has been restarted successfully.
audit log: [{'action': 'restart', 'service': 'checkout'}]
```

The audit log is the truth; the model's wording only paraphrases it. In the .NET run, a rejection was
reported as *"The system cannot perform this task at the moment. Please try again later."*, inviting the
user to retry what a colleague had refused. **Show users the decision from your own code.**

What if someone sends "approved" for a restart the agent never asked about? The notebook forges one:

```text
Ignored an approval response with id 'call_forged' because it did not match the active approval
occurrence identity; ...
audit log: []
```

The session records which requests are open. That protection is only as good as the session store, and
you must still check **who** may approve.

## Beyond the code here

- **Other tool types.** Besides your functions, an agent can use tools run by the model service (web
  search, file search, code interpreter) where the chat client supports them, tools from MCP servers
  (lesson 14), and other agents as tools (lesson 13). See
  [tools](https://learn.microsoft.com/agent-framework/agents/tools/).
- **Traces.** The framework emits OpenTelemetry data you can send to a monitoring service
  (lesson 18).
- **A test page.** [DevUI](https://learn.microsoft.com/agent-framework/integrations/by-component/ui/devui/)
  (preview) is a local web page for chatting with your agents and workflows and reading traces. It is a
  sample app for development, not for production.
- **A real user interface.** [AG-UI](https://learn.microsoft.com/agent-framework/integrations/by-component/ui/ag-ui/)
  is a protocol for connecting web apps to agents, with streamed text, tool progress and approval
  requests on screen. The .NET hosting package is a preview.

## When another framework fits

Agent Framework is one of several good options. Choose by your team and platform, not by fashion.

| Option | Shape | Consider it when |
|---|---|---|
| Agent Framework | Agents and graph workflows, Python and .NET | You build on Azure and Foundry, or need .NET |
| LangGraph | Graphs of steps, from the LangChain family | Your team already uses LangChain |
| CrewAI | Teams of agents described by role | You want role-based collaboration in Python |
| OpenAI Agents SDK | Light agents with handoffs | You are committed to that ecosystem |
| No framework | Your own loop (lesson 04) | One model call, one or two tools |

Foundry hosted agents accept your own code whichever library it uses
([deploy your own code](https://learn.microsoft.com/azure/foundry/agents/quickstarts/quickstart-deploy-own-code)).

## Design guidance

- **Set your own loop limit.** `max_iterations` (`MaximumIterationsPerRequest` in .NET) counts trips to
  the model, not tool runs, and defaults to 40. With a limit of 1 the notebook still ran two tools,
  because the model asked for both at once. `max_function_calls` caps executions.
- **Make tools explain their failures.**
- **Put hard rules in function middleware and judgement in approval.** Prompt instructions are requests,
  not controls.
- **Validate structured output twice:** shape with the class, values against what you know.
- **Log model calls with chat middleware from the start.**

## On Azure

### Foundry models, your host

Set `MODEL_PROVIDER=foundry` in `.env` (lesson 02) and the notebook and app run against your Foundry
deployment. Outside this course you would use the Foundry connector directly, signing in with
Microsoft Entra ID instead of a key:

```python
from agent_framework import Agent
from agent_framework.foundry import FoundryChatClient    # package agent-framework-foundry
from azure.identity import DefaultAzureCredential

agent = Agent(
    client=FoundryChatClient(
        project_endpoint=os.environ["FOUNDRY_PROJECT_ENDPOINT"],
        model=os.environ["FOUNDRY_CHAT_MODEL"],
        credential=DefaultAzureCredential(),
    ),
    name="ops",
    instructions="You are an operations assistant. Use tools to get facts.",
    tools=[opsdesk.get_service_health, restart_service],
)
```

In .NET, the `Microsoft.Agents.AI.Foundry` package adds `AsAIAgent` to `AIProjectClient`. See the
[Microsoft Foundry provider](https://learn.microsoft.com/agent-framework/integrations/by-component/model-providers/microsoft-foundry).
`DefaultAzureCredential` suits development; in production prefer a managed identity (lesson 20).
Approval, guards and validation stay where they are, whichever model you use.

### Where the agent runs

| Option | Who runs the loop | Choose it when |
|---|---|---|
| Your own app or container | Your Agent Framework code | You want full control of hosting |
| Foundry **hosted agent** | Your code, on Foundry compute | You want Foundry to provide the endpoint, scaling and agent identity |
| Foundry **prompt agent** | Foundry, from a definition | Instructions and tools are enough, with no custom code |

Lesson 06 builds the service-managed kind and lesson 21 covers deployment.

## Common mistakes

| What you see | Likely cause | Fix |
|---|---|---|
| The next question has no idea what "it" refers to | No session, or a new one per run | Keep one session per conversation |
| Requests grow slower and dearer | The whole history is resent | Trim or summarise (lesson 08); keep tool results small |
| `ValidationError` from `reply.value` | The model did not produce the shape | Describe the JSON in the instructions; handle the error |
| A confident claim after a tool failed | The model was told only "Function failed" | Return an explanatory message from the tool |
| A rejection is reported as a system fault | You showed the model's paraphrase | Report decisions from your own code |
| `AttributeError` in chat middleware | A streaming run returns a stream, not a result | Check `context.stream` |

## The desk so far

The operations desk now runs on a framework: it keeps a conversation, streams its answers, returns a
typed triage, guards its tools and restarts a service only after a yes. Its memory lasts only as long
as you store the session, it cannot search the runbooks by meaning, and it runs only on your machine.
Lesson 06 moves the agent into Azure.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells. It takes a few minutes on a
laptop.

1. In section 2, count the model calls before reading the output.
2. In section 3, add a fifth question and predict its token count.
3. In section 6, rewrite the error message and watch the answer change.
4. In section 8, read the audit log after each run, not the model's sentence.

**.NET:** the same ideas with `IChatClient` and `AIAgent`, including approval with
`ApprovalRequiredAIFunction`:

```bash
cd lessons/05-agent-framework
dotnet run app.cs
```

## Trade-offs

| You gain | You pay |
|---|---|
| Much less plumbing to write and test | Behaviour you must learn to inspect |
| Sessions, approval and streaming that work together | Coupling to the framework's message and session formats |
| One programming model across providers | Providers still differ, as structured output showed |
| New features with each release | Versions to pin, and some features marked experimental |

Skip the framework when you make one model call with no tools and no history: the client from lesson 03
is shorter. Keep the hand-written loop of lesson 04 in mind even when you use a framework, because it
is what you are debugging.

## Check yourself

**1. An agent answered a question, and the next run has no idea what "it" refers to. Why?**

<details>
<summary>Answer</summary>

No session was passed, or a new one was created for each run. An agent holds configuration, not
conversation.

</details>

**2. A conversation of thirty questions has become slow and costly. What is happening?**

<details>
<summary>Answer</summary>

The session holds the whole history, including old tool results, and all of it is sent on every model
call. Trim or summarise it and keep tool results small.

</details>

**3. A tool raised an exception and the agent told the user there is no on-call engineer. Fix it.**

<details>
<summary>Answer</summary>

The model was only told "Function failed" and filled the gap. Catch the error in the tool, log the
details yourself, and return a message saying the answer is unknown and what to do.

</details>

**4. When would you use function middleware, and when approval?**

<details>
<summary>Answer</summary>

Function middleware for rules a program can decide, such as allowed service names or caller
permissions. Approval for decisions that need a person, such as restarting production. Both can apply
to one tool.

</details>

**5. Your structured output parses every time. Is it safe to page people on `severity`?**

<details>
<summary>Answer</summary>

No. Parsing proves the shape only. In this lesson a valid object rated a payment outage `sev3` and a
thumbnail `sev1`. Measure accuracy first and add code rules for cases you can decide without a model.

</details>

**6. You set `max_iterations=1`. Can two tools still run?**

<details>
<summary>Answer</summary>

Yes. The limit counts trips to the model. If it asks for two tools in one reply, both run.
`max_function_calls` limits executions.

</details>

## Key points

- Agent Framework runs the tool loop; you keep the instructions, tools and rules.
- An agent is configuration. A session is one conversation, resent in full on every call.
- Streaming shows text earlier; it does not finish earlier.
- Structured output guarantees at most a shape. Check values.
- A tool that fails without explanation invites a confident wrong answer.
- Middleware is where rules live; approval is where people decide.

## Read more

- [Agent Framework overview](https://learn.microsoft.com/agent-framework/overview/)
- [Tools](https://learn.microsoft.com/agent-framework/agents/tools/) and [tool approval](https://learn.microsoft.com/agent-framework/agents/tools/tool-approval)
- [Sessions](https://learn.microsoft.com/agent-framework/concepts/agents/conversations/session) and [middleware](https://learn.microsoft.com/agent-framework/concepts/agents/middleware/)
- [Microsoft Foundry provider](https://learn.microsoft.com/agent-framework/integrations/by-component/model-providers/microsoft-foundry)
