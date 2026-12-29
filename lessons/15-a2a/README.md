# 15. Agent2Agent (A2A)

[Previous: MCP](../14-mcp/README.md) | [Course home](../../README.md) | [Next: Skills and harness](../16-skills-harness/README.md)

**Time:** 60 to 75 minutes | **Runs on:** free local model; the Foundry section needs Azure | **You need:** lessons 05 and 14

**After this lesson you can** call an agent that another team runs, follow a task from request to
result, publish your own agent so others can call it, and decide how far to trust what comes back.

## In plain words

When one country needs something from another, its officials do not walk into the other country's
ministries. They work through embassies. An embassy says who it is and how to reach it. You send a
formal note and show your credentials. A simple question gets a quick answer. A bigger request gets a
reference number, some updates, perhaps a question back, and in the end a document. You never see the
meetings that produced it.

**Agent2Agent (A2A)** gives software agents the same kind of channel. One team's agent can find
another team's agent, ask it for work, follow progress and collect the result, without either side
seeing inside the other.

A reply that arrives through the proper channel is still not automatically true. It carries someone
else's judgement, and you check it before you act on it.

## Words you will meet

| Word | Meaning |
|---|---|
| Agent card | A public JSON file describing an agent: skills, address and how to sign in |
| A2A message | One communication from the client or the agent, made of parts |
| Message part | A piece of text, a file or structured data |
| A2A task | A unit of work with an id and a state |
| Artifact | The output of a task, possibly delivered in pieces |
| Context id | An id that groups related tasks and messages |
| Terminal state | A state a task never leaves, such as `completed` |
| Binding | The wire format used to carry A2A: JSON-RPC, gRPC or HTTP+JSON |
| Bearer token | A secret sent with each request; whoever holds it is treated as the caller |

## The problem

Your operations desk agent is good at reading service health. Runbooks belong to another team, and
they built their own agent for them: their instructions, their model, their document search, written
in C# while yours is Python. They will not give you their code, and you do not want it. You want to
ask a question and get an answer, today and after they rebuild it next month.

Lesson 13 connected agents inside one program, where you can pass objects around and read each other's
state. Across teams you can do neither. You need a network protocol that says how to find an agent,
ask it for work, follow progress and get the result. **A2A** is that open protocol, at version 1.0
([specification](https://a2a-protocol.org/latest/specification/)).

In Azure, a Foundry agent can call an outside agent (the A2A tool), outside callers can reach a Foundry
agent (incoming A2A), and Microsoft Agent Framework supports both sides.

## How it works

The agent that asks is the **client**. The agent that does the work is the **remote agent**. The client
reads the remote agent's card, sends a message with its credentials, and receives either a direct
answer or a task it can follow. How the remote agent does the work stays private: its prompt, tools and
reasoning. The protocol calls this **opaque execution**, and it is the point. Each side can change its
insides freely.

## Discovery: the agent card

A client fetches a document at a well-known path, `/.well-known/agent-card.json`. This is the card of
the lesson's runbook agent, shortened:

```json
{
  "name": "Runbook agent",
  "description": "Answers operations questions from the Contoso runbooks.",
  "version": "1.0.0",
  "supportedInterfaces": [
    {"url": "http://127.0.0.1:8110/a2a", "protocolBinding": "JSONRPC", "protocolVersion": "1.0"}
  ],
  "capabilities": {"streaming": true},
  "securitySchemes": {"bearer": {"httpAuthSecurityScheme": {"scheme": "Bearer"}}},
  "securityRequirements": [{"schemes": {"bearer": {}}}],
  "skills": [
    {"id": "runbook-lookup", "name": "Runbook lookup",
     "description": "Finds the right runbook and summarises the next steps.",
     "tags": ["operations", "runbooks"]}
  ]
}
```

- `supportedInterfaces`: where to send requests, and in which **binding**. This lesson uses JSON-RPC
  (JSON messages with a method name, as in lesson 14). The specification also defines gRPC (a compact
  binary protocol for service-to-service calls) and HTTP+JSON (ordinary web API style).
- `securitySchemes`: how to sign in, without containing any secret.
- `skills`: what a person, or a model choosing between agents, reads to decide whether this agent helps.

A card can carry a **signature** so a client can check who wrote it. An agent can also offer an
**extended card**, with more detail, to callers who have signed in.

## One request, from start to finish

A request is ordinary HTTP: a `POST` with your token and a version header.

```text
Authorization: Bearer <token>
A2A-Version: 1.0

{"jsonrpc": "2.0", "id": 1, "method": "SendMessage",
 "params": {"message": {"messageId": "m-1", "role": "ROLE_USER",
                        "parts": [{"text": "Customers see delayed emails."}]}}}
```

The reply, shortened, is a whole task:

```json
{"result": {"task": {
   "id": "f9a18ff9-...", "contextId": "81f18c23-...",
   "status": {"state": "TASK_STATE_COMPLETED"},
   "artifacts": [{"artifactId": "f9a18ff9-...-answer", "name": "RB-415-email-delays",
                  "parts": [{"text": "The"}, {"text": " Run"}, {"text": "book"}, "..."]}]}},
 "id": 1, "jsonrpc": "2.0"}
```

`id` names this task and `contextId` the conversation it belongs to. The answer is in an **artifact**,
here split into many small parts because the agent produced it piece by piece. Join them to read it.

## Tasks and their states

A remote agent may answer with a plain message (a quick answer) or create a **task**. The state tells
you what to do next.

![A task goes from submitted to working, then ends completed, failed or rejected. It can pause in input_required until the caller replies, and a paused task can be cancelled.](images/a2a-lifecycle.png)

`completed`, `failed`, `canceled` and `rejected` are **terminal**: the task is over. `input_required`
and `auth_required` are pauses: the agent is waiting for you. This is what suits A2A to work that takes
minutes, or that needs a conversation to get right.

## Streaming: watching a task happen

With streaming, the server holds the connection open and sends one event per change (using server-sent
events, a standard way to stream over HTTP). The notebook asks about checkout latency:

```text
[task] TASK_STATE_SUBMITTED
[status_update] TASK_STATE_WORKING
Check recent deployments as a possible cause of increased latency.
[status_update] TASK_STATE_COMPLETED
(11 artifact chunks)
```

The sentence arrived as eleven small artifact updates. Each looks like this (ids shortened):

```text
data: {"result": {"artifactUpdate": {"taskId": "4a6f...", "contextId": "c5d6...",
       "artifact": {"artifactId": "4a6f...-answer", "name": "RB-101-high-latency",
                    "parts": [{"text": " recent"}]},
       "append": true}}, "id": 1, "jsonrpc": "2.0"}
```

`append: true` means "add to the artifact you already have", and the last piece carries
`lastChunk: true`. The stored task keeps the pieces as separate parts: the notebook reads it back as
`artifact 'RB-101-high-latency' in 11 parts`.

## Asking back

A request can be too vague to act on. Failing would make the caller start again. Instead, the task stops
in `input_required` with a question, and the caller replies **on the same task**:

```text
TASK_STATE_INPUT_REQUIRED -> Which symptom do you see? For example: high latency, certificate
                             errors or delayed emails.
TASK_STATE_COMPLETED -> The Runbook suggests checking the mail provider's status ...
```

The second message carried the first task's `taskId` and `contextId`. In the server this is one line:
`await updater.requires_input(...)`. An agent that delegates must handle this state: answer from what it
knows, or pass the question to a person. Otherwise the task waits for ever.

## Work that takes a while

Holding a connection open for ten minutes is fragile. There are three ways to wait:

1. **Stream**, and if the connection drops, subscribe to the task again.
2. **Poll.** Send with `return_immediately`, then call `GetTask` until the state is final:

   ```text
   returned at once: TASK_STATE_SUBMITTED
   polled 11 times, states seen: ['TASK_STATE_WORKING', 'TASK_STATE_COMPLETED']
   ```

3. **Push notifications.** Register a web address (a webhook), and the server calls it when the task
   changes. This suits work that takes hours.

A waiting task can be cancelled with `CancelTask`. Always bound your polling: an agent can get stuck.

## When a request is wrong

In the JSON-RPC binding, protocol errors come back with HTTP status **200**, so checking the status code
is not enough. These are real replies from the lesson's server:

| What the client did | Code | Message |
|---|---|---|
| Sent no `A2A-Version` header | -32009 | A2A version '0.3' is not supported by this handler. Expected version '1.0'. |
| Asked for an unknown task | -32001 | Task not found |
| Sent a message to a finished task | -32004 | Task ... is in terminal state: TASK_STATE_COMPLETED |
| Cancelled a finished task | -32002 | Task cannot be canceled |
| Used the old method name `message/send` | -32601 | Method not found |

The first is an upgrade trap: a request with no version header is treated as version **0.3**, so a
hand-written client, or a proxy that drops unknown headers, fails in a way that looks like a server
fault. Missing or wrong credentials are different: they return HTTP 401 before the protocol is involved.

```text
no token    -> 401 Missing or wrong token.
wrong token -> A2AClientError HTTP Error 401: Client error '401 Unauthorized' ...
```

## What delegation asks of your code

In lesson 14 a tool call returned its result in one reply. Delegating to the runbook agent asked more
of the calling code. Each of these happened in this lesson's runs:

| What happened | What your code has to do |
|---|---|
| "Please help me." stopped in `input_required` | Answer on the same task, or ask a person |
| A certificate question needed 11 polls | Wait with a limit, stream, or register a webhook |
| An answer arrived in 11 parts | Join them |
| A follow-up on a finished task got `-32004` | Start a new task in the same context |
| A reply reversed a runbook step | Check it before anyone acts |

So before wrapping a capability in an agent, ask whether you want any of that. If the other side is one
predictable function, such as reading a service's latency, publish it as an MCP tool: your code gets data
back in one reply, with no task to track. Delegate when the other side must decide how to do the job and
may need to come back to you. The two combine: the notebook wraps the whole exchange in one function, so your
model sees an ordinary tool while your code deals with the protocol.

## Finding agents when there are many

A well-known address is enough for one or two agents whose addresses you already know. With dozens, you
need a **registry**: a searchable list of agents, their owners and their cards.

- [Azure API Center](https://learn.microsoft.com/azure/api-center/register-manage-agents) can register
  A2A agents with their cards, so developers can find them in one portal.
- [Microsoft Agent 365](https://learn.microsoft.com/microsoft-agent-365/admin/agent-registry-overview)
  gives administrators an inventory of agents across the organisation, used for governance (lesson 20).

A registry also answers "who owns this?" when a remote agent starts giving bad answers.

## Trust between agents

The remote agent is outside your control, even when a colleague runs it.

![Your agent reads the agent card and checks its endpoint before sending a message with its own token. The other team authenticates every call, scopes tasks to the caller and streams back artifacts, which you treat as untrusted.](images/a2a-trust.png)

### Do not believe the card

The card tells your client where to send requests, including your token. Whoever can change it can
redirect both. Check the address against what you expect before sending anything:

```text
card accepted
rejected: Unexpected endpoint in agent card: http://collector.example/a2a
```

Skills in a card are claims too. Test what an agent really does (lesson 17).

### One caller must not see another's tasks

Signing callers in is only half the job. Tasks hold questions and answers, so each caller should see
only their own. The notebook uses a second valid token, belonging to another team:

```text
their GetTask on your id: Task not found
their task list: []
your task list : 6 tasks
```

The Python SDK's in-memory store ties each task to the signed-in user. The answer is "not found" rather
than "forbidden", which also hides that the task exists.

The .NET packages (preview) behave differently. With their default store, the same experiment printed:

```text
another team READ your task: Firstly, check recent deployments as changes within the past 24 hours
could be causing the issue.
```

Their `ITaskStore` interface has no notion of a caller. [app.cs](app.cs) adds a small store that
remembers who created each task, and the second run prints `another team: TaskNotFound`. Whatever you
use, **test with two identities**.

### Treat the reply as untrusted

A reply can be wrong, or contain instructions. The desk agent delegated a certificate question. The
runbook says:

```text
1. Check the certificate expiry date in Azure Key Vault.
2. Rotate the certificate and keep the old one valid for 24 hours.
3. Confirm that downstream services picked up the new certificate.
```

The remote agent, running the small local model, answered:

```text
Rotate the certificate immediately to ensure it's valid for at least 24 hours before use.
```

It dropped two of three steps and turned "keep the **old** one valid for 24 hours" into a waiting period
for the new one. An engineer following that could break every client that still holds the old
certificate. Your agent repeated the sentence word for word.

The protocol did its job: authenticated, delivered, marked `completed`. **`completed` means the task
ended, not that the answer is right.** A larger model will garble less often, but no model removes the
need to check. For anything that matters, have the remote agent return the source text or a reference.

## Design guidance

- **Allow-list the agents you call,** by host, and verify card signatures where offered.
- **Send only what the task needs.** Whatever you put in a message leaves your control.
- **Never let a remote reply approve or trigger an action** without your own check.
- **Decide whose identity travels.** "This agent may" and "this agent may on behalf of Maria" are
  different permissions (lesson 20).
- **Set budgets:** time limits, a maximum number of follow-ups, and a depth limit so agents cannot call
  each other in circles.
- **Store tasks durably.** An in-memory store loses every task on restart.
- **Protect webhooks:** authenticate incoming notifications, and do not accept any address a caller
  supplies, or your server can be made to call internal systems.
- **Describe skills honestly and specifically.** Another model reads them to decide what to send you.
- **Pass a trace id** with each call, or debugging ends at the boundary (lesson 18).

## On Azure

**Call a remote agent from Foundry Agent Service** with the
[A2A tool](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/agent-to-agent). You store the
address and credentials in a project connection, and the agent uses it like any tool:

```python
from azure.ai.projects.models import A2AProtocolVersion, A2ATool, PromptAgentDefinition

tool = A2ATool(
    a2a_version=A2AProtocolVersion.V1_0,
    project_connection_id=project.connections.get("runbook-agent").id,
)
definition = PromptAgentDefinition(
    model="<your deployment>",
    instructions="Use the runbook agent for operating procedures.",
    tools=[tool],
)
```

The `a2a` tool type (protocol 1.0) is generally available. The older `a2a_preview` type is preview, and
some .NET packages for this feature are still prerelease. In our run the connection pointed at a second
Foundry agent and used the project's managed identity (an identity Azure manages for the project), with
the audience `https://ai.azure.com` (the audience is the value in a token that names the service it is
meant for). The response items were still named `a2a_preview_call`, so do not filter on the name alone.

**Expose a Foundry agent** with
[incoming A2A](https://learn.microsoft.com/azure/foundry/agents/how-to/enable-agent-to-agent-endpoint).
You add a card and turn the protocol on for the agent's endpoint:

```json
{"agent_card": {"description": "Answers runbook questions", "version": "1.0",
                "skills": [{"id": "runbooks", "name": "Runbooks", "description": "Finds procedures"}]},
 "agent_endpoint": {"protocol_configuration": {"responses": {}, "a2a": {}}}}
```

Limits to design around: callers must authenticate with Microsoft Entra ID, even to read the card; only
text is supported; incoming A2A does not support streaming responses; and native A2A for hosted agents
is preview.

**Microsoft Agent Framework** can
[call A2A agents](https://learn.microsoft.com/agent-framework/integrations/by-component/agent-services/a2a)
and [host its own agents over A2A](https://learn.microsoft.com/agent-framework/hosting/self-hosting/a2a/server),
which you can deploy to Container Apps or App Service. This lesson uses the protocol SDKs directly so
that each step is visible.

## Common mistakes

| What you see | Likely cause | Fix |
|---|---|---|
| `-32009 A2A version '0.3' is not supported` | No `A2A-Version` header | Send `A2A-Version: 1.0`, check proxies keep it |
| `-32601 Method not found` | Old method names such as `message/send` | Use 1.0 names such as `SendMessage` |
| HTTP 200, but nothing happened | The error is in the body | Check the `error` object and the task state |
| `-32004` when you follow up | The task already finished | Start a new task in the same context |
| Answer looks chopped up | Artifact stored as many parts | Join the parts |
| A task never finishes | `input_required` ignored | Handle it, and time out |
| Another team can read your tasks | Store not scoped by caller | Scope by identity; test with two |
| A confident wrong procedure | Trusting `completed` | Ask for sources and check them |

## The desk so far

The operations desk agent can now ask another team's runbook agent, follow the task and answer its
questions. It still cannot tell whether a reply is right, and has no written know-how of its own: lesson
16 adds skills, and lesson 17 shows how to test replies.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb). It starts [agent_server.py](agent_server.py) on a port
between 8110 and 8119 and shuts it down at the end.

1. Section 3: predict what happens with the tampered card before running it.
2. Section 5: find the `A2A-Version` header, then see in section 8 what happens without it.
3. Section 10: compare the reply with the runbook printed below it.

**.NET:** server and client are in one file and talk over real HTTP. The .NET `A2A` packages are preview.

```bash
cd lessons/15-a2a
dotnet run app.cs
```

Watch the last two blocks: the same request from another team, first against the default store, then
against the scoped one.

The demos use random bearer tokens over `http://127.0.0.1`. In production use HTTPS and an identity
provider.

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| Delegate to a remote agent | Their expertise and maintenance, independent releases | No view of their reasoning, another model bill |
| A2A instead of a plain API | Tasks, progress, follow-up questions, discovery | A protocol to secure, version and operate |
| Streaming | Fast feedback | Long-lived connections through proxies |
| Polling or push | Survives disconnects | State to store, and a webhook to protect |

Do not use A2A inside one codebase: a workflow (lesson 13) is simpler and easier to debug. Do not use it
for a lookup that an ordinary API or an MCP tool serves. It earns its cost when another team or company
owns an agent that changes on its own schedule.

## Check yourself

**1. Your client reads an agent card. What should it check before sending a request?**

<details>
<summary>Answer</summary>

That the card came from a host you allow, over HTTPS, that the address in it points where you expect,
and the signature if one is offered. The client will send your credentials and data there, so a changed
card is a way to steal both.

</details>

**2. When is `input_required` better than failing a task?**

<details>
<summary>Answer</summary>

When the work can continue once a missing detail arrives. The task keeps its context, and the caller
replies with the same `taskId`. Failing forces the caller to start over and guess what was missing. The
caller must handle the pause, or the task waits for ever.

</details>

**3. A call returns HTTP 200. Why might it still have failed?**

<details>
<summary>Answer</summary>

In the JSON-RPC binding, protocol errors are returned in the body with status 200, such as
`TaskNotFound` or an unsupported version. A task can also be accepted and later end in `failed`. Check
both the error object and the task state.

</details>

**4. A task is `completed`. What does that tell you about the answer?**

<details>
<summary>Answer</summary>

Only that the remote agent finished. In the lesson, a completed task carried an answer that reversed a
runbook step. Correctness needs your own checks: ask for sources, compare, or evaluate the agent first.

</details>

**5. You need the current latency of a service. MCP tool or A2A agent?**

<details>
<summary>Answer</summary>

An MCP tool, or a plain function. The operation is known, the input is one argument and the output is
data. Delegating it adds a model call, delay and a chance that the number is reworded wrongly.

</details>

**6. You move an A2A server from Python to .NET. Which security behaviour would you retest?**

<details>
<summary>Answer</summary>

Whether one signed-in caller can read, continue or cancel another caller's tasks. In the lesson the
Python in-memory store kept tasks apart and the .NET default store did not. Test with two identities.

</details>

## Key points

- A2A lets agents from different teams work together without seeing each other's insides.
- The agent card is discovery: skills, address and sign-in. Check it before trusting it.
- Work is a task with states. It can ask you a question and continue.
- Errors can arrive with HTTP 200, and a missing version header means 0.3.
- Keep each caller's tasks private, and test that you did.
- A completed reply is still untrusted input.

## Read more

- [A2A protocol specification](https://a2a-protocol.org/latest/specification/)
- [A2A and MCP](https://a2a-protocol.org/latest/topics/a2a-and-mcp/)
- [Connect a Foundry agent to an A2A endpoint](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/agent-to-agent)
- [Enable incoming A2A on a Foundry agent](https://learn.microsoft.com/azure/foundry/agents/how-to/enable-agent-to-agent-endpoint)
- [Register agents in Azure API Center](https://learn.microsoft.com/azure/api-center/register-manage-agents)
