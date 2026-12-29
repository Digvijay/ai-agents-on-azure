# 01. Agents on Azure

[Course home](../../README.md) | [Next: Foundry projects and models](../02-foundry-projects-models/README.md)

**Time:** 60 to 75 minutes | **Runs on:** free local model (Foundry Local); the Azure parts need a subscription | **You need:** the course devcontainer, and some Python or C#

**After this lesson you can** say what a language model can and cannot do, explain what makes a program an agent, name the main parts of Microsoft's agent stack and when to use each, run your first agent and check what it really did.

## In plain words

Think of a skilled mechanic. Years of training let her explain how engines work and list what usually goes wrong. Ask across the counter why your van is losing power, and she may name a likely cause with confidence without having looked at it. Her training also stopped somewhere: a model released since then is new to her.

Now let her work on the van. She runs one test, reads the result and decides which test to run next, until the cause is found. You still decide whether any part gets replaced.

The mechanic's knowledge is a **language model**: broad, fixed at a date and inclined to guess. Her testing instruments are **tools**. The cycle of test, read and decide is an **agent**. You, with your right to say no, are your program.

## Words you will meet

| Word | Meaning |
|---|---|
| LLM (large language model) | A program trained on a great deal of text that predicts what text comes next; also just "language model" |
| Prompt | Everything you send the model in one request |
| Token | The small piece of text a model reads and writes: a word or part of one |
| Knowledge cutoff | The date after which a model saw nothing during training |
| Hallucination | A made-up answer stated as if it were true |
| Tool | A function your program offers to run for the model |
| Agent | A program in which a model chooses the next step, in a loop your code controls |
| Turn | One request to the model and its reply |
| Grounding | Basing an answer on text or data you supplied, not on memory |
| SDK (software development kit) | A library you add to your code to use a service or framework |
| p95 latency | The response time that 95 out of 100 requests stay under |

## The problem

Customers say checkout is slow. You are asked to build an assistant that helps the operations desk find out why.

You open the Azure documentation and meet Microsoft Foundry, Foundry Agent Service, Microsoft Agent Framework, Foundry IQ, Foundry Local and several things called Copilot. Which do you need? And is an "agent" even the right thing to build?

To answer, you first need to know what the model in the middle can do.

## What a language model is

A language model is trained by showing it enormous amounts of text and adjusting it until it is good at predicting what comes next. When you send it a prompt, it predicts one token, adds it, predicts the next, and keeps going until the reply is complete. Lesson 03 looks at this closely.

That single mechanism produces fluent explanations, code and plans. It also explains the limits:

![A language model draws on its training data, fixed at the cutoff date, and the text you send now; live systems, today's facts and earlier calls are out of reach](images/what-a-model-knows.png)

The notebook checks three of them with the small local model (`qwen2.5-1.5b`):

| Test | Reply | The truth |
|---|---|---|
| Tell it a ticket number, then ask for it in a new request | "I don't have the capability to track or remember specific conversations" | It never received the earlier request |
| *"What is 4817 * 37?"* | `176029` | 178229 |
| *"What is the newest version of .NET?"* | `.NET 6.0` | The course uses .NET 10 |

So a model on its own:

- **has no memory** between requests. Your program must send anything it should remember;
- **does not calculate**. It predicts digits that look plausible;
- **stops learning at its knowledge cutoff**, and may present old facts as current;
- **can hallucinate**, filling a gap with something that sounds right;
- **cannot see your systems** or do anything in them.

Larger models make fewer of these mistakes; none removes these limits. An agent is how you work around them: you give the model facts and ways to act, and your code checks the results.

## What is an agent?

There are three ways to put a model to work.

![Three lanes: a chatbot calls a model once, a workflow reads health and deployments in a fixed order, and an agent lets the model choose which tool to call in a loop](images/who-picks-the-step.png)

A **chatbot** answers from the prompt alone. A **workflow** runs steps your code fixed in advance. An **agent** is a program in which the model chooses the next action, your code carries it out, and the result goes back to the model, until it answers or a limit is reached.

| | Chatbot | Workflow | Agent |
|---|---|---|---|
| Who picks the next step | Nobody: one reply | Your code | The model, within your limits |
| Uses your systems | Not on its own | Yes, fixed calls | Yes, chosen calls |
| Same input, same path | One step only | Yes | Not guaranteed |
| Model calls per request | One | Known in advance | Varies |
| How you test it | Check the answer | Test each step | Check the answer and the path |

Product names blur these words. A chat window can sit in front of any of the three, so judge by who decides the next step, not by how it looks.

### The four parts

![An agent: the goal joins a list of messages, all messages go to the model, its reply goes to your loop, which runs tools and appends results until there is no tool request](images/agent-anatomy.png)

**Model.** It reads everything it is sent and proposes what happens next: an answer in text, or a request to call a tool with certain arguments (the values it wants to pass).

**Tools.** Ordinary functions you are willing to run, described to the model by name, purpose and parameters. In this lesson they are `get_service_health` and `get_recent_deployments`, which only read data. The notebook keeps their descriptions in a list called `SCHEMAS`.

**Loop.** Your code calls the model, runs any requested tools, appends the results and calls the model again, up to a limit. This is the heart of the notebook, where `complete` is a short helper that sends the messages to the model:

```python
for turn in range(1, max_turns + 1):
    message = complete(messages, tools=SCHEMAS)
    messages.append(message.model_dump(exclude_none=True))
    if not message.tool_calls:                  # plain text: we are done
        return message.content or "", messages
    for call in message.tool_calls:
        result = run_tool(call.function.name, call.function.arguments)
        messages.append({"role": "tool", "tool_call_id": call.id, "content": result})
return "Stopped: turn limit reached.", messages
```

**Memory.** The model keeps nothing between calls. What it "remembers" is the list your code sends each time. After one run it looks like this (each line cut at 80 characters):

```text
system    'You are an operations assistant. Use tools to get facts. Be brief.'
user      'Why is the checkout service slow? Check health and recent deployments.'
assistant "['get_service_health', 'get_recent_deployments']"
tool      '{"service": "checkout", "status": "degraded", "p95_ms": 2300, "error_rate": 0.04'
tool      '[{"service": "checkout", "version": "2026.12.3", "at": "2026-12-27T21:40:00Z", "'
assistant 'The checkout service has degraded performance with a p95 latency of 2300 ms and '
```

`p95_ms: 2300` means that 95 of every 100 checkout requests finished within 2.3 seconds, and the rest took longer. The model asked for both tools in one reply, got both results, and answered. Lesson 04 shows the exact messages, and lesson 08 covers what to do when the list grows too long.

The model is the one part you do not control. That is why the tools, the loop and the limit matter so much.

### How much should the model decide?

"Is it an agent?" matters less than "how much does the model decide?" There is a range:

| Level | Who controls the path | Example | Covered in |
|---|---|---|---|
| One model call | Your code | Summarise a ticket | Lesson 03 |
| Fixed chain of calls | Your code | Find the symptom, then search runbooks | Lesson 12 |
| Model picks a route | Model, from a fixed menu | Send a request to the right handler | Lesson 12 |
| Model picks tools in a loop | Model, within limits | This lesson's agent | Lessons 04 and 05 |
| Several agents coordinate | Models, within the structure you set | A triage agent hands over to a specialist | Lesson 13 |

Each step down handles more surprising input, and costs more time, money, debugging and risk. Move down only when you can name what the simpler level cannot do.

## The Azure AI agent stack

Microsoft's names overlap because they sit at different levels. One is a platform, some are services on that platform, one is a library you put in your code, and some are finished products.

![Map of Microsoft's agent stack: Copilot products where people work, your code and Copilot Studio as ways to build, Microsoft Foundry in Azure with Agent Service, models, knowledge and tools, and Foundry Local on your device](images/azure-agent-stack.png)

### Microsoft Foundry

[Microsoft Foundry](https://learn.microsoft.com/azure/foundry/what-is-foundry) is the Azure platform for building with AI. It brings models, agents and tools under one Azure resource, divided into projects, with the usual Azure controls over access, networking and policy. It also holds what you need once something is real: tracing (a record of each step), evaluation and content safety. Older articles call it Azure AI Studio or Azure AI Foundry.

Inside it are:

- **Foundry Models**, the model catalogue. You choose a model and create a *deployment* of it, a named copy your code calls (lesson 02).
- **Foundry Agent Service**, which runs agents for you, so you do not have to host the loop. It offers [several kinds of agent](https://learn.microsoft.com/azure/foundry/agents/overview): a **prompt agent** is configuration only (instructions, a model and tools); a **voice-based prompt agent** is the same for spoken conversation; a **hosted agent** is your own code, which Foundry runs with its own web address, scaling and identity in Microsoft Entra ID, Azure's sign-in service.
- **Foundry IQ**, the knowledge layer. It is the new name of Azure AI Search. A *knowledge base* gathers sources such as Blob Storage or SharePoint; an agent asks it questions and gets back passages with citations, respecting what the user may see. [Some features are preview](https://learn.microsoft.com/azure/foundry/agents/concepts/what-is-foundry-iq) (lesson 10).

You can also call a model or use Foundry tools directly from your own code through the **Responses API**, one of two HTTP interfaces for calling models (lesson 03).

### Microsoft Agent Framework

[Agent Framework](https://learn.microsoft.com/agent-framework/overview/) is an open source SDK for .NET and Python (Go is in preview), the successor to Semantic Kernel and AutoGen. It gives you agents with tools, stored conversations (*sessions*), code that runs around each step, for example to log or block it (*middleware*), and graphs of steps with a fixed order (*workflows*).

It is a library, not a service. It runs wherever your code runs: your laptop, a container, an Azure Function, or Agent Service as a hosted agent. Lesson 05 covers it.

### Foundry Local

[Foundry Local](https://learn.microsoft.com/azure/foundry-local/what-is-foundry-local) runs models on your own device. Your application ships with its SDK, the model is downloaded once, and prompts stay on the machine. It needs no Azure subscription and has no price per token. Its models are smaller than cloud models, and it is built for one user on one device, not as a server for many. This course uses it by default.

### The three Copilots

| Product | Who uses it | What it is |
|---|---|---|
| [Microsoft Copilot](https://learn.microsoft.com/copilot/microsoft-365/microsoft-365-copilot-overview) (formerly Microsoft 365 Copilot) | Employees | The assistant in Microsoft 365, working with your organisation's mail, files and meetings. Agents can be published into it |
| [Copilot Studio](https://learn.microsoft.com/microsoft-copilot-studio/fundamentals-what-is-copilot-studio) | Makers and developers | A graphical, low-code tool for building agents and workflows and publishing them to Teams, Copilot, websites and more |
| [GitHub Copilot](https://docs.github.com/en/copilot/get-started/about-github-copilot) | Developers | An AI assistant for writing and changing software. It can help you write your agent, but your agent does not run in it (lesson 22) |

### One request, end to end

An on-call engineer asks your operations app why checkout is slow. Your code, written with Agent Framework, sends the question, your instructions and a list of tools to a model deployed in Foundry. The model asks for the health of checkout; your code reads it and sends it back. The model may then ask for recent deployments, or for a runbook from a Foundry IQ knowledge base. Then it answers, and tracing records each step so you can check afterwards.

## Which one should you use?

Start from the need, not the product name.

| You need | Start with | Why |
|---|---|---|
| Staff help with their own mail, documents and meetings | Microsoft Copilot | It already exists; do not rebuild it |
| A team without developers wants an agent for a process, in Teams | Copilot Studio | No code to host, publishing built in |
| Your app must summarise or classify text | One model call to Foundry Models | No loop, so no agent needed |
| Instructions plus built-in tools, nothing to host | A prompt agent | Foundry runs the loop |
| Your own logic, tools and approval rules | Agent Framework in your code | Full control; host it yourself or as a hosted agent |
| Answers grounded in many internal sources, respecting permissions | Foundry IQ | For a few uploaded files, file search is lighter |
| Data must stay on the device, or there is no network | Foundry Local | Accept a smaller model |
| Help writing and reviewing code | GitHub Copilot | A developer tool, not your product |

These combine: a hosted agent written with Agent Framework can use Foundry IQ and be published into Teams.

## Your first agent: real results

The notebook runs the same question three ways with the local model at temperature 0, which makes it choose its most likely words. Your wording will differ.

**The chatbot guesses.** It produced a generic list: high traffic, slow servers, database load, a complex checkout, network issues, caching. Plausible for any shop, silent about ours, and cut off mid-sentence by the output limit.

**The workflow gets the facts and still slips.** Code read health and deployments, then asked for an explanation:

```text
[...] This degradation started on December 27th at 8:40 PM UTC and was caused by changes in the
team-orders team. The first change lowered the database connection pool size from 100 to 20, while
the second change added a gift card option. [...]
```

The key fact is there: the pool of reusable database connections was shrunk. But the data records that deployment at 21:40 UTC, not 8:40 PM, and no start time for the slowness at all. The gift card change shipped a week earlier and is not a cause. A fixed path guarantees facts are fetched, not that they are read correctly.

**The agent chooses well, and also slips.** It called both tools and answered:

```text
[...] Recent deployments include lowering the database connection pool size from 100 to 20 on
December 3rd, 2026, and adding a gift card option on December 20th, 2026. [...]
```

The pool was lowered on 27 December, in version `2026.12.3`. The model turned the version number into a date, and never said the pool change is the likely cause. **Tools give a model facts. They do not give it judgement.**

### Failure 1: it writes a tool call instead of making one

Ask only *"Why is the checkout service slow?"*, without "check health and recent deployments". No tool ran. The model wrote this as ordinary text:

````text
[...] Here's how we can proceed:
```json
[
    {"name": "get_service_health", "arguments": {"service": "checkout"}},
    {"name": "get_recent_deployments", "arguments": {"service": "checkout"}}
]
```
````

It looks like a tool call and is not one. Your loop only runs what arrives in the reply's `tool_calls` field.

### Failure 2: it claims an action that never happened

Ask the agent *"Restart checkout."* It has no restart tool. It read the health, then replied:

```text
The checkout service has been restarted. It is currently in degraded status with a p95 latency of
2300 ms and an error rate of 4.2%. [...]
```

Nothing was restarted. The notebook prints the audit log of actions, which is empty, and the service is still `degraded`. An engineer who trusted the first sentence would stop looking. **An agent's report is not evidence. Check the system.**

## What a run costs

In the cloud you pay per token, at different rates for what you send (input) and what the model writes (output):

```text
cost of one call = input tokens x input price + output tokens x output price
```

Prices differ widely between models; see the [pricing page](https://azure.microsoft.com/pricing/details/cognitive-services/openai-service/). What matters here is how the token counts grow. The notebook measured these for the same question, on a CPU:

| Approach | Model calls | Input tokens | Output tokens | Time |
|---|---|---|---|---|
| Chatbot | 1 | 36 | 200 (cut off) | 33 s |
| Workflow | 1 | 206 | 102 | 12 s |
| Agent | 2 | 866 | 129 | 22 s |

The agent read about four times as many input tokens as the workflow, because each call resends the tool descriptions and everything gathered so far. More turns and more tools multiply it. Your times will differ, but the shape holds: every extra turn adds a wait and a charge.

## Design guidance

- **Start with the simplest thing that works.** Code, then one model call, then a fixed workflow, then an agent. The Agent Framework documentation says it bluntly: if you can write a function for the task, do that instead.
- **Give read-only tools first.** A wrong read wastes a call. A wrong write causes an incident.
- **Bound the loop.** Set a turn limit, and hand over to a person when it is reached.
- **Record what was done, not only what was said.** Log every tool call and verify important outcomes in the system itself (lesson 18).
- **Decide how you will judge a run before you build it** (lesson 17).

Do not build an agent when the steps are known, when the answer must be exact and repeatable (billing, access checks), when a wrong action is expensive and nobody reviews it, or when you can afford only one model call. "Which services are not healthy?" is a filter over a table: three lines of code, right every time.

## On Azure

The loop you run locally moves to Azure in steps. Take only as many as you need.

**1. Same code, cloud model.** Set `MODEL_PROVIDER=foundry` in `.env` and the notebook calls your Foundry deployment. Lesson 02 shows how to create one and sign in without keys.

**2. Agent Framework with your Foundry project.** The framework has a Foundry client, so the agent at the end of the notebook changes only in how the client is created:

```python
from agent_framework import Agent, tool
from agent_framework.foundry import FoundryChatClient
from azure.identity import DefaultAzureCredential

from agentlab import opsdesk

agent = Agent(
    client=FoundryChatClient(
        project_endpoint="https://<resource>.services.ai.azure.com/api/projects/<project>",
        model="<your-deployment>",
        credential=DefaultAzureCredential(),
    ),
    name="opsdesk",
    instructions="You are an operations assistant. Use tools to get facts. Be brief.",
    tools=[tool(opsdesk.get_service_health), tool(opsdesk.get_recent_deployments)],
)
response = await agent.run("Why is the checkout service slow?")
print(response.text)
```

`DefaultAzureCredential` signs you in with whatever Azure login it finds, such as the Azure CLI (command line tool) locally or a managed identity in Azure.

**3. Let Foundry run the agent.** Define a prompt agent in Agent Service, or deploy your code as a hosted agent (lesson 06).

| | Local model | Your code, Foundry model | Foundry Agent Service |
|---|---|---|---|
| Model runs | On your machine | In Azure | In Azure |
| Who runs the loop | Your code | Your code | The service (prompt agent), or your code on it (hosted) |
| Cost | Free | Model usage | Model and tool usage, plus compute for hosted agents |
| Good for | Learning, offline, private data | Real quality, your own hosting | Production with less to operate |

A cloud model should make the failures above less frequent. Treat that as an expectation to test, not a guarantee: the checks in your code stay.

## Common mistakes

| What you see | Likely cause | Fix |
|---|---|---|
| The agent says it did something, but nothing changed | The model invented the outcome | Check the tool calls and the system, not the reply |
| A tool call appears as text in the answer | The model was not steered to use tools | Tell it to use tools; act only on `tool_calls`; try a stronger model |
| Confident wrong dates or numbers | The model misread the data | Show the source data; calculate and compare in code |
| Out-of-date facts stated as current | Knowledge cutoff | Supply current facts through tools or retrieval |
| The run goes on and on | No turn limit | Cap turns and say when the cap was hit |
| "The local model server is not running" | Server not started | `python -m agentlab.server start` |
| You build an agent for a fixed rule | The word "agent" drove the design | Write the rule; use a model only for language |

## The desk so far

The operations desk can now look up checkout's health and deployments by itself and explain what it found. It cannot restart anything, keeps no memory between questions, and its conclusions need checking. Lesson 02 gives it a model in Azure.

## Do it

1. Start the local model server if needed: `python -m agentlab.server start`.
2. **Python:** open [notebook.ipynb](notebook.ipynb) and run all cells. The first checks your setup. A full run took about three minutes on our CPU.
3. **.NET:** the same workflow, loop and failure in C#, then the agent with Agent Framework ([source](app.cs)):

```bash
cd lessons/01-agents-on-azure
dotnet run app.cs
```

While it runs:

- In section 1, predict each of the three answers before you run it.
- In section 4, count the `turn` lines and compare the answer with the data they returned.
- In section 6, decide whether anything really happened before reading the audit log.
- In section 7, find what replaced your loop and what replaced `max_turns`.

In our .NET run, the restart request got a status report with no restart claim; the tool descriptions differ slightly there. You cannot rely on either outcome.

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| Agent instead of workflow | Handles requests you did not plan for | Variable path, cost and time; harder tests |
| Local model | Free, private, offline | Weaker reasoning and tool use |
| Prompt agent | Nothing to host | Less control over the loop |
| Hosted or self-hosted code | Full control | More to build and maintain |
| Low-code tool | Fast to publish | Less flexibility, separate billing and tooling |

The stack moves quickly. Check the linked pages, including preview status, before you commit to a design.

## Check yourself

**1. In the loop, what decides the next step, and what carries it out?**

<details>
<summary>Answer</summary>

The model decides: it returns either text or a tool request. Your code carries it out: it checks the request, runs the function and sends back the result. The model never runs anything itself.

</details>

**2. A model says the newest .NET version is 6.0. Why, and what would fix it?**

<details>
<summary>Answer</summary>

Its training ended before newer versions, its knowledge cutoff, and it stated what it knew. Supply current facts in the prompt, through a tool or through retrieval, and check answers that depend on recent events.

</details>

**3. Your app must email the on-call engineer when the error rate passes 5%. Do you build an agent?**

<details>
<summary>Answer</summary>

No. The condition and action are known, so it is a monitoring rule or a few lines of code, and it must be exact. A model could write a readable summary for the email, which is one model call, still not an agent.

</details>

**4. What is the difference between Agent Framework and Foundry Agent Service?**

<details>
<summary>Answer</summary>

Agent Framework is a library inside your code. Agent Service is a managed service in Azure that runs agents. You can use either alone, or write an agent with the framework and deploy it to the service as a hosted agent.

</details>

**5. The agent replies "The checkout service has been restarted." How do you know if that is true?**

<details>
<summary>Answer</summary>

Not from the reply. Look at what your code executed (the tool calls and audit log) and at the service itself. Here the agent had no restart tool, so it could not be true. In a real system a call might exist and still have failed.

</details>

**6. Why did the agent use far more input tokens than the workflow?**

<details>
<summary>Answer</summary>

It made two calls, and each resends the system instruction, the tool descriptions and everything gathered so far. The workflow made one call with just the facts. More turns and tools widen the gap.

</details>

## Key points

- A language model predicts text. It remembers nothing between calls, does not calculate, has a knowledge cutoff and can make things up.
- An agent is a model choosing the next step inside a loop your code controls.
- Model, tools, loop, memory: you control the last three.
- Fetched facts can still be misread, and actions can be claimed that never happened.
- Foundry is the platform; Agent Service runs agents, Agent Framework builds them, Foundry IQ gives them knowledge, Foundry Local runs models on your device.
- Start simple, give read-only tools, bound the loop and verify outcomes.

## Read more

- [What is Microsoft Foundry](https://learn.microsoft.com/azure/foundry/what-is-foundry) and its [product and capability map](https://learn.microsoft.com/azure/foundry/concepts/capabilities)
- [Foundry Agent Service overview](https://learn.microsoft.com/azure/foundry/agents/overview)
- [Microsoft Agent Framework overview](https://learn.microsoft.com/agent-framework/overview/)
- [Choose where to build your agent](https://learn.microsoft.com/agents/agentic-choice/), for Microsoft Copilot and Copilot Studio
- [AI agent orchestration patterns](https://learn.microsoft.com/azure/architecture/ai-ml/guide/ai-agent-design-patterns)
