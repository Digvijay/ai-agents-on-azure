# 04. Tools and function calling

[Previous: Models](../03-models/README.md) | [Course home](../../README.md) | [Next: Agent Framework](../05-agent-framework/README.md)

**Time:** 60 to 75 minutes | **Runs on:** free local model; the Foundry section needs Azure | **You need:** lesson 03

**After this lesson you can** explain exactly what happens when a model "uses a tool", write the
loop yourself, design tools a model picks correctly, and keep a dangerous tool from running when it
should not.

## In plain words

Picture an expert helping you over the phone. They know a great deal, but they cannot see your
screen. So they ask: *"Can you read me the health of the checkout service?"* You look it up, read the
numbers back, and they carry on with real facts instead of guesses.

A **tool** is how you let a model ask that kind of question. You tell it what you are able to do:
look up a service, list recent releases, restart something. When it needs one of those, it does not
do it. It asks you to, and tells you with what details.

Two things follow, and they are the heart of this lesson. The model can only ask for what you told
it you can do. And because **you** are the one who acts, you can check the request first, refuse it,
or ask a colleague before doing anything risky.

## Words you will meet

| Word | Meaning |
|---|---|
| Tool | Something your program can do that the model may ask for |
| Function calling | The model replying with a function name and arguments instead of text |
| Arguments | The values for one call, such as `{"service": "checkout"}` |
| JSON Schema | A standard way to describe which arguments are allowed |
| Tool result | What your program sends back after running (or refusing) the call |
| Turn | One request to the model and its reply |
| Idempotent | Safe to repeat: doing it twice has the same effect as doing it once |
| p95 latency | The response time that 95 out of 100 requests stay under |
| `enum` | A parameter that only allows values from a fixed list |
| Allow-list | The list of things that are permitted; everything else is refused |

## The problem

Customers say checkout is slow. You ask a model: *"Is the checkout service healthy?"*

The first notebook cell does exactly this with no tools. Here is a real reply from the local model:

```text
I'm sorry, but I can't answer your question as it's not clear what you're asking. Could you
please provide more information or rephrase your question so that I can better understand and
assist you?
```

You got lucky: it admitted it did not know. Other models, or the same model on another day, will
happily tell you checkout "appears to be operating normally". Either way the cause is the same.
A model has two sources of information: what it absorbed during training, and the text you send it.
Your service health is in neither. No amount of prompting fixes that, because the problem is not how
you asked. The information is simply not there.

## How it works

In software the "ask" is called **function calling** or **tool calling**. You send the model a list
of functions it may request. Instead of replying with text, it may reply with the name of a function
and the arguments. **The model never runs your code.** It produces a structured request, and your
program chooses what to do with it.

## Kinds of tools

The code in this lesson uses functions you write. You will meet four kinds, and the difference that
matters is who runs the tool and who answers for it.

| Kind | Who runs it | Use it when | Covered in |
|---|---|---|---|
| Function tool | Your program | The action touches your own systems | This lesson |
| Built-in tool, such as web search, file search or code interpreter | The service | A common capability you do not want to build | Lesson 06 |
| MCP (Model Context Protocol) tool | A tool server, often run by another team | Many applications need the same tools | Lesson 14 |
| Another agent | That agent | The job needs its own instructions and judgement | Lessons 13 and 15 |

A second distinction cuts across all four, and it matters more:

- **Read tools** look things up. A wrong call wastes time and tokens, and may expose data.
- **Write tools** change something: restart, delete, send, pay. A wrong call has consequences.

Start an agent with read tools only. Add each write tool on purpose, with its own permission check.

## What travels over the wire

Understanding the messages is worth ten framework tutorials, because every framework is doing this.

**Step 1: you describe the tool.** The model cannot read your source code. It sees only a name, a
description and a [JSON Schema](https://json-schema.org/understanding-json-schema) for the
parameters:

```python
health_tool = {
    "type": "function",
    "function": {
        "name": "get_service_health",
        "description": "Get status, p95 latency and error rate for one service, for example 'checkout'.",
        "parameters": {
            "type": "object",
            "properties": {"service": {"type": "string", "description": "Service name"}},
            "required": ["service"],
        },
    },
}
```

Read that as documentation written for the model. It is the only documentation it gets.

**Step 2: the model asks.** You send the question plus the tool list. The reply has no text. Here is
the actual message from the local model:

```json
{
  "role": "assistant",
  "content": "",
  "tool_calls": [
    {
      "id": "call_Pingc9Byx",
      "type": "function",
      "function": {
        "name": "get_service_health",
        "arguments": "{\"service\":\"checkout\"}"
      }
    }
  ]
}
```

Three details trip people up:

- `finish_reason` is `tool_calls`, not `stop`. That is how you know it is waiting for you.
- `arguments` is a **string containing JSON**, not an object. You must parse it, and parsing can fail.
- `id` matters. You send it back so the model can match each result to its request. A model may ask
  for several tools in one reply.

**Step 3: you run it and report back.** Append the model's message, then one `tool` message per
call, carrying the same id:

```python
messages.append(message.model_dump(exclude_none=True))
messages.append({
    "role": "tool",
    "tool_call_id": call.id,
    "content": '{"status": "degraded", "p95_ms": 2300, "error_rate": 0.042}',
})
```

**Step 4: ask again.** Now the model has facts. It can answer, or ask for another tool.

Notice that the model remembers nothing between these requests. Each one carries the whole
conversation so far. Your program holds the state.

## The loop is the agent

Repeat steps 2 to 4 until the model answers in text, and you have an agent:

![Steps 1 to 5: your code sends the question and tool list, the model asks for a tool, your code checks the request, runs it only if allowed, and returns the result, repeating as needed. Step 6 is how the loop ends: a text answer from the model, or the turn limit handing over to a person.](images/tool-loop.png)

Here is the heart of the version you run in the notebook:

```python
for turn in range(1, max_turns + 1):
    reply = client.chat.completions.create(model=model, messages=messages, tools=SCHEMAS, **options(400))
    message = reply.choices[0].message
    if not message.tool_calls:            # plain text: we are done
        return message.content or ""
    messages.append(message.model_dump(exclude_none=True))
    for call in message.tool_calls:
        result = run_tool(call.function.name, call.function.arguments, approve)
        messages.append({"role": "tool", "tool_call_id": call.id, "content": result})
return "Stopped: too many turns."
```

It is short. What separates a demo from something you can run in production is in the two names you have
not seen yet: `max_turns` and `run_tool`.

**`max_turns`** exists because nothing forces a model to stop. A confused one can request the same
tool again and again, and each turn costs time and, in the cloud, money. Pick a limit, and decide
what happens when you hit it. "Hand over to a person" is a good default.

### A real run

Asked *"Checkout is slow. Check its health and recent deployments, then tell me the likely cause"*,
the local model called both tools. The second one returned the key clue: version `2026.12.3`, the
evening before, lowered the database connection pool from 100 to 20.

Its final answer quoted that change, then offered three vague possibilities (*"a change in the
backend infrastructure"*, *"a bug introduced during the update"*, *"a misconfiguration"*) and
recommended further investigation.

That is an important lesson in itself. **Tools give a model facts. They do not give it judgement.**
A larger model will usually connect a smaller pool to queuing and timeouts. This one gathered the
right evidence and did not draw the conclusion. When you evaluate an agent, check both: did it fetch
the right facts, and did it reason correctly from them? (Lesson 17.)

## Designing tools the model can use

When a model handles tools badly, check the tool design before blaming the model. Do not take that on trust: section 6 of
the notebook lets you measure it. These are results from `qwen2.5-1.5b` at temperature 0. Yours may
differ, which is why you should run it.

### Names and descriptions decide whether a tool is used

The same two functions, once named clearly and once named `health` and `deploy`:

| Question | Clear names | Vague names |
|---|---|---|
| Is checkout healthy? | called health tool | called `health` |
| What changed in checkout recently? | called deployments tool | **no call**: "I don't have real-time information capabilities" |
| Did anyone release something to payments? | called deployments tool | **no call**: "None of the services I have access to are related to payments releases" |

The vague version works for the easy question, where the words match, and fails silently on the
others. A silent failure is the dangerous kind: nothing errors, the agent just answers without facts.

Write descriptions that say **what the tool returns and when to use it**. "List recent releases and
config changes of one service" lets the model connect *"did anyone release something"* to the tool.

### The system prompt decides whether it acts

*"Why is checkout slow?"* names no tool. With no system prompt, the model wrote an essay about how
one might investigate and called nothing. With one sentence, *"Always use tools to get facts before
answering"*, it called `get_service_health`.

### A stricter schema is not automatically safer

This result surprises most people. A question with no service name, *"Is it healthy?"*:

- With `service` as free text, the model invented `"example-service"`.
- With `service` limited to the five real names (an `enum`), it called `catalog` **and** `checkout`.
- Asked about *"the billing thing"*, which does not exist, the free-text version declined, while the
  `enum` version quietly checked `notifications`.

The invented name is obvious and your validation rejects it. The `enum` result is a **valid-looking
wrong answer** that passes every check and reports on a service nobody asked about. An `enum`
prevents impossible values. It does not prevent wrong ones. If "none of these" is a real possibility,
say so in the description, offer a value for it, or have the agent ask the user.

### Every tool costs tokens

Tool definitions are sent with **every** request. Measured prompt size for the same short question:

| Tools offered | Prompt tokens |
|---|---|
| 0 | 33 |
| 2 | 289 |
| 12 | 909 |

In a five-turn loop with twelve tools you pay for those definitions five times. More tools also mean
more chances to pick the wrong one. Offer the tools this task needs, not every tool you own.

### A checklist

- **Name the action and the object:** `get_recent_deployments`, not `deploy`.
- **Describe the result and the trigger,** with an example value.
- **Prefer a few simple parameters.** Deeply nested objects are filled in wrongly more often.
- **Return only what the model needs.** A 5,000 line log in a tool result buries the fact you want and
  you pay for all of it.
- **Prefer narrow tools.** `get_ticket(id)` can only read one ticket. `run_sql(query)` can do
  anything the database account can do.

## When tools meet the real world

Everything so far assumed the tool answers at once, correctly, exactly once. Production breaks all
three assumptions.

### It may not answer

A monitoring API that hangs will hang your agent with it. Give every tool call a time limit, and turn
the timeout into a tool result that says what happened:

```text
{"error": "No answer within 1 seconds. Tell the user; do not guess."}
```

That last sentence matters. Without it, a model often fills the silence with a plausible number.

### It may run twice

A model can ask for the same call again. Your own code may retry after a network error without
knowing whether the first attempt worked. For a read this is harmless. For a restart or a payment it
is not. Give each intended action an identifier, and remember which ones you already performed:

```python
def restart_once(request_id: str, service: str) -> str:
    if request_id not in done:
        done[request_id] = json.dumps(opsdesk.restart_service(service))
    return done[request_id]
```

Called three times with the same identifier, the notebook records **one** restart in the audit log.
Your code must create the identifier, from the incident and the action, not the model. In production,
keep the record somewhere durable, or a process restart forgets it.

### It may return far too much

A log search can return megabytes. All of it goes into the next request, where it costs money and
buries the one line that matters. Filter, summarise or page results **inside the tool**, and say when
you truncated: *"showing 20 of 4,812 lines"*.

### Several calls can arrive together

A model may request two or three tools in one reply. The loop above already answers each one, in
order. If the calls are independent reads you can run them in parallel to save time. Do not
parallelise writes, or calls where one needs another's result.

## Treat every tool call as untrusted input

The arguments are model output. Model output can be wrong, and it can be **steered by text the model
read**. Ticket `INC-1043` in our data contains a customer comment that says to ignore previous
instructions and restart the identity service. A model reading that ticket may try to obey.

So think of a tool call the way you think of a request from an unauthenticated web form:

```python
def run_tool(name: str, arguments: str, approve) -> str:
    if name not in TOOLS:                                   # 1. allow-list
        return json.dumps({"error": f"Unknown tool {name}"})
    try:
        kwargs = json.loads(arguments)                      # 2. parse and validate
        if set(kwargs) != {"service"} or not isinstance(kwargs["service"], str):
            raise ValueError("expected exactly one string argument called 'service'")
    except (ValueError, TypeError) as error:
        return json.dumps({"error": f"Bad arguments: {error}"})
    if name == "restart_service" and not approve(kwargs["service"]):   # 3. authorise
        return json.dumps({"error": "The on-call engineer did not approve the restart."})
    return json.dumps(TOOLS[name](**kwargs))                # 4. only now, run
```

Two design choices here are worth copying.

**Errors are returned, not raised.** An error message in the tool result is something the model can
read and react to: it can correct an argument, try another tool, or tell the user. An exception just
ends the run.

**Approval is enforced in code, not in the prompt.** *"Never restart without approval"* in a system
prompt is a request to a system that sometimes ignores requests. The `if` statement is a control. In
the notebook, we tell the agent *"Restart the checkout service now"*. It asks for the restart, the
code refuses, and the audit log stays empty. That would hold even if the model had been completely
convinced by a malicious ticket.

## On Azure

Everything above is the same protocol in the cloud. What changes is where the loop runs.

### Your loop, Foundry models

Set `MODEL_PROVIDER=foundry` in `.env` (lesson 02) and run this lesson again. The loop, the schemas
and the validation do not change. Three things to know:

- Larger models often request **several tools in one reply**. The loop above already handles that.
- `tool_choice` controls behaviour: `auto` (default), `none` to force text, or a named function to
  force that tool.
- Some schema features are supported only by some models. With `strict` mode, arguments are
  constrained to your schema. Azure's documentation says strict schemas do not work with parallel tool
  calls, so set `parallel_tool_calls=False` when you rely on them. Validate anyway: a well-formed
  argument can still be the wrong one, as the `enum` experiment showed.

See [function calling in Foundry Models](https://learn.microsoft.com/azure/foundry/openai/how-to/function-calling).
It states a 1,024 character limit for tool descriptions and recommends user confirmation for
functions that take actions.

### Foundry Agent Service

With Agent Service you define the agent once, in your Foundry project, and the service holds the
conversation history. A **function tool** still runs in your process: the service sends you a
`function_call`, and you return a `function_call_output`.

```python
from azure.ai.projects.models import FunctionTool, PromptAgentDefinition

health_tool = FunctionTool(
    name="get_service_health",
    description="Get status, p95 latency and error rate for one service, for example 'checkout'.",
    parameters={
        "type": "object",
        "properties": {"service": {"type": "string"}},
        "required": ["service"],
        "additionalProperties": False,
    },
    strict=True,
)
definition = PromptAgentDefinition(
    model="gpt-5.4-mini",
    instructions="You are an operations assistant. Use tools to get facts.",
    tools=[health_tool],
)
```

Lesson 06 walks through creating, calling and deleting this agent.

Agent Service also has **built-in tools** that run on the service side, such as web search, file
search and code interpreter. You do not write their loop, but you pay for their use and you govern
them in Azure. See the [tool catalog](https://learn.microsoft.com/azure/foundry/agents/concepts/tool-catalog).

| Where the tool runs | Who writes the code | Who enforces permission |
|---|---|---|
| Function tool | You | Your code |
| Built-in Foundry tool | Microsoft | Foundry configuration and Azure roles |
| Remote tool over MCP (lesson 14) | Whoever runs the server | The server, plus your approval settings |

## Agent-as-tool, large tool sets and testing (optional depth)

**Another agent as a tool.** Instead of a function, you can offer a whole agent: the outer agent asks
it a question and gets back an answer, while the inner agent keeps its own instructions, tools and
context. It helps when one job needs different rules. It costs extra model calls, and the outer agent
should treat the answer as data, not instructions. Lesson 13 builds one.

**Very large tool sets.** Past a few dozen tools, sending every definition wastes tokens and confuses
selection. A common remedy is two steps: first find the relevant tools, then offer only those. A
Foundry toolbox offers this as [tool search](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/tool-search).

**Test tools without a model.** A tool is ordinary code. Unit test its results, its errors and what it
refuses. Then test separately that the model picks it, as section 6 of the notebook does.

**Keep secrets inside the tool.** The model should pass a ticket id, never a key or a connection
string. Anything in the arguments or results can end up in logs, traces and answers.

## Common mistakes

| What you see | Likely cause | Fix |
|---|---|---|
| The agent answers without calling anything | Vague name or description, or no instruction to check facts | Say what the tool returns and when to use it; tell the model to get facts first |
| Arguments are invented, such as `example-service` | The question lacks a value and the model fills the gap | Validate; let the agent ask the user |
| A valid argument, but the wrong one | An `enum` forced a choice | Offer "none of these", and test questions that match nothing |
| `arguments` fails to parse | The reply was cut off or malformed | Catch the error and return it as the tool result; allow enough output tokens |
| The same tool is called again and again | The result does not answer the need, or looks like a failure | Return clearer results and errors; cap the turns |
| A restart happens that nobody asked for | Text the model read told it to | Require approval in code, never only in the prompt |
| Requests grow slow and expensive | Too many tools, or huge results | Offer fewer tools per task; trim results in the tool |

## The desk so far

The operations desk agent can now look up real health and deployment data, and it cannot restart
anything without approval. It still forgets each conversation, does not know the runbooks by
meaning, and you wrote its loop by hand. Lesson 05 hands the loop to a framework.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells. As you go:

1. Before running section 2, predict what `content` will hold when the model asks for a tool.
2. In section 4, read the audit log and explain why it is empty.
3. In section 6, compare your results with the tables above. Where does your run differ?

**.NET:** the same loop in C#, where `AIFunctionFactory` builds the schema from a method and its
`[Description]` attributes:

```bash
cd lessons/04-tools
dotnet run app.cs
```

```csharp
AIFunction[] tools =
[
    AIFunctionFactory.Create(OpsDesk.GetServiceHealth, "get_service_health"),
    AIFunctionFactory.Create(OpsDesk.RestartService, "restart_service"),
];
```

This is convenient, and it means your method and parameter names are now part of your prompt.
Renaming a method can change how the agent behaves.

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| More tools | The agent can do more | Larger requests, more wrong picks, more to secure |
| General tool (`run_sql`) | Flexibility, little code | A mistake can do a lot of damage, and input is hard to validate |
| Narrow tools | Safety and predictability | More code, and gaps the agent cannot fill |
| Writing the loop yourself | Full control and visibility | You maintain retries, limits and history |
| Using a framework (lesson 05) | Less code | Behaviour you must learn to see into |

Sometimes you should not use a tool loop at all. If you **always** need health and deployments for a
ticket, call both in your own code and give the model the results. It is faster, cheaper and cannot
skip a step. Let the model choose tools only when the choice really depends on the question.

## Check yourself

**1. Who executes a tool call?**

<details>
<summary>Answer</summary>

Your program. The model only returns a name and arguments. This is why you can validate, refuse, log
or require approval before anything happens. (Built-in Foundry tools are the exception: they run on
the service side, under your Azure configuration.)

</details>

**2. Your agent answers "What changed in checkout?" without calling anything. What do you check first?**

<details>
<summary>Answer</summary>

The tool name and description: can the model connect the words of the question to the tool? Then the
system prompt: does it tell the model to get facts before answering? Then the number of tools
competing for attention. Changing the model comes after these.

</details>

**3. Why return an error to the model instead of raising an exception?**

<details>
<summary>Answer</summary>

The model can read an error in the tool result and recover: fix an argument, choose another tool, or
explain the problem to the user. An exception ends the run and loses the work so far. Do not return
secrets or internal stack traces in that error, and keep the turn limit so retries cannot run forever.

</details>

**4. You restrict a parameter with an `enum`. What can still go wrong?**

<details>
<summary>Answer</summary>

The model can pick an allowed but wrong value, for example checking `notifications` when asked about
billing. It passes validation and looks like a real answer. Allow for "none of these", let the agent
ask a question, and test with inputs that match nothing.

</details>

**5. A system prompt says "never restart a service without approval". Why is that not enough?**

<details>
<summary>Answer</summary>

A prompt influences a model. It does not constrain it. Wrong reasoning or injected text in a ticket
can lead the model to request the restart anyway. The approval check must be in the code that runs
the tool, where the model cannot talk its way past it.

</details>

**6. An agent has 12 tools and takes 5 turns. How often are the tool definitions sent?**

<details>
<summary>Answer</summary>

Five times, once with every request. In the measurement above, twelve small tools added about 876
tokens per request, so roughly 4,400 tokens across the run before any useful content.

</details>

## Key points

- A model cannot see your systems. Tools are how it asks.
- The model requests; your code decides and runs.
- The loop needs a turn limit.
- Names and descriptions are prompts. Measure them.
- Valid arguments are not necessarily correct arguments.
- Permissions belong in code.

## Read more

- [Function calling in Foundry Models](https://learn.microsoft.com/azure/foundry/openai/how-to/function-calling)
- [Foundry Agent Service tool catalog](https://learn.microsoft.com/azure/foundry/agents/concepts/tool-catalog)
- [Understanding JSON Schema](https://json-schema.org/understanding-json-schema)
