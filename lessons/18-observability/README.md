# 18. Observability

[Previous: Evaluation](../17-evaluation/README.md) | [Course home](../../README.md) | [Next: Safety and guardrails](../19-safety-guardrails/README.md)

**Time:** 60 to 75 minutes | **Runs on:** free local model; the Azure sections need a subscription | **You need:** lessons 05 and 14

**After this lesson you can** record what an agent did, read a trace to find why a run went wrong,
measure tokens, time, cost and outcomes per run, and keep personal data out of your telemetry.

## In plain words

After a disappointing race, a runner does not guess what went wrong. The watch recorded it: every
kilometre with its time and heart rate. One slow stretch on the hill explains a finishing time that
otherwise looks like a bad day, and comparing it with a good run shows what changed.

**Observability** is that record for an agent. Every step it takes is noted with its start, how long it
took, how it ended and a few facts, so that afterwards you can see exactly what happened and what it
cost, and compare a bad run with a good one.

Before sharing a route, a sensible runner hides where it starts and ends, because the record can reveal
where they live. Agent records need the same care: many people can read them, so private content stays
out unless you decide otherwise.

## Words you will meet

| Word | Meaning |
|---|---|
| Span | One timed step, with a status and attributes (key and value pairs) |
| Trace | All the spans of one request, linked into a tree by a shared trace id |
| Metric | A number collected over many runs, such as tokens used |
| Instrumentation | Code that creates spans and metrics |
| OpenTelemetry | The vendor-neutral standard for producing and sending telemetry |
| Exporter | The part that sends telemetry somewhere: console, memory or a service |
| Median, p95 | Half of runs are faster than the median; 95 of every 100 are faster than p95 |
| Trace sampling | Keeping only some traces, to control cost |
| Telemetry | Everything you collect: traces, metrics and logs |

(In lesson 17, "trace" meant a record of an agent's calls and answer. Here it is the span tree, which
holds the same facts and more.)

## The problem

A user writes: "The assistant told me something strange about checkout yesterday." In an ordinary
service you would read the code path for that request. An agent has no fixed path: the model chose which
tools to call, with what arguments, how many times to go round and what to say, and it may choose
differently next time. You cannot rerun yesterday.

If you did not record the run while it happened, it is gone. In Azure the records go to **Application
Insights**, part of Azure Monitor, and **Foundry tracing** shows them next to your agents. You can
produce and read the same records on your laptop for free.

## How it works

Your code, and the libraries it uses, create spans and metrics as they work. OpenTelemetry collects them,
and an exporter sends them wherever you choose.

![An agent run produces spans and metrics, which are redacted inside your process and then exported to the console locally, or to Application Insights in Azure, where Foundry tracing shows them.](images/telemetry-path.png)

There are three kinds of telemetry. **Traces** answer "what happened in this run?". **Metrics** answer
"how are we doing overall?". **Logs** are the messages your program writes, which OpenTelemetry can carry
alongside.

## What a trace of an agent looks like

The notebook gives an agent two tools, one of which always times out, and asks for the deployment log of
checkout. The answer:

```text
The requested information could not be retrieved due to an internal failure. Please try again later.
```

The trace behind it:

```text
handle ticket                                     14.10s
  invoke_agent desk                               14.09s  tokens in=704 out=38
    chat qwen2.5-1.5b-instruct-generic-cpu:4       6.02s  tokens in=330 out=20  ["tool_calls"]
    execute_tool get_deploy_log                    0.00s  ERROR TimeoutError
    chat qwen2.5-1.5b-instruct-generic-cpu:4       8.07s  tokens in=374 out=18  ["stop"]
```

![The root span handle ticket contains invoke_agent desk, which contains a chat span that requested a tool, a failed execute_tool span, and a second chat span that wrote the answer.](images/trace-tree.png)

Read it from the top. `handle ticket` is **your** span, wrapped around the run so you can find it by
ticket number. `invoke_agent` covers the whole agent run. Inside is the loop of lesson 04: the model asks
for a tool (`finish_reasons` is `tool_calls`), the tool runs, the model writes the answer (`stop`). The
failure is one line deep while both parents look healthy, and the answer sounds reasonable. Without the
trace, nobody would know the deployment system is down.

### Inside one span

This is what an exporter sends, shortened:

```json
{
  "name": "chat qwen2.5-1.5b-instruct-generic-cpu:4",
  "context": {"trace_id": "0x6314b5c2...", "span_id": "0xa8bc1905..."},
  "parent_id": "0x1b14da4c...",
  "start_time": "2026-12-28T19:51:27.454126Z",
  "end_time": "2026-12-28T19:51:33.476169Z",
  "status": {"status_code": "UNSET"},
  "attributes": {
    "gen_ai.operation.name": "chat",
    "gen_ai.provider.name": "openai",
    "gen_ai.request.model": "qwen2.5-1.5b-instruct-generic-cpu:4",
    "gen_ai.response.finish_reasons": "[\"tool_calls\"]",
    "gen_ai.usage.input_tokens": 330,
    "gen_ai.usage.output_tokens": 20
  }
}
```

`parent_id` builds the tree. A status of `UNSET` means "no error reported". The provider says `openai`
because the local server speaks the OpenAI protocol.

### Shared names: the GenAI conventions

The `gen_ai.*` names come from the
[OpenTelemetry GenAI semantic conventions](https://github.com/open-telemetry/semantic-conventions-genai),
a shared dictionary for AI telemetry ("GenAI" means generative AI). Because libraries use the same names,
a backend can chart tokens without knowing your framework.

| Item | Names you will see |
|---|---|
| Spans | `invoke_agent <agent>`, `chat <model>`, `execute_tool <tool>` |
| Model | `gen_ai.request.model`, `gen_ai.response.finish_reasons` |
| Tokens | `gen_ai.usage.input_tokens`, `gen_ai.usage.output_tokens` |
| Failure | span status, `error.type` |

The conventions are still in **development**. The newest revision renames the metrics that the libraries
here still emit (`gen_ai.client.token.usage`, `gen_ai.client.operation.duration`), so check dashboards when
you upgrade.

## Turning it on

[Agent Framework](https://learn.microsoft.com/agent-framework/agents/observability) creates these spans
itself. You decide where they go. In Python, instrumentation is on by default and needs a configured
OpenTelemetry provider:

```python
provider = TracerProvider(resource=Resource.create({"service.name": "opsdesk-agent"}))
provider.add_span_processor(SimpleSpanProcessor(exporter))
trace.set_tracer_provider(provider)
enable_instrumentation(enable_sensitive_data=False)     # no prompts or results

with tracer.start_as_current_span("handle ticket", attributes={"app.ticket.id": "INC-1042"}):
    result = await agent.run(question)
```

In .NET you wrap the model client (for `chat` and `execute_tool` spans) and the agent (for
`invoke_agent`):

```csharp
var client = Lab.ChatClient().AsBuilder().UseOpenTelemetry(sourceName: Source).Build();
var agent = new ChatClientAgent(client, instructions: "...", name: "desk", tools: [.. tools])
    .AsBuilder().UseOpenTelemetry(sourceName: AgentSource).Build();
```

## Four bad runs, four different marks

Debugging is pattern recognition. The notebook produces four failures.

![Four failures and their marks: a failed tool shows as an execute_tool error, a cut answer only in finish_reasons length, a skipped lookup as a missing execute_tool span, and a truncated tool call as errors with no token counts.](images/bad-run-shapes.png)

**1. A tool failed.** Shown above: an error on a child span, healthy parents.

**2. The answer is cut off.** A tight output limit and a question that needs a long answer:

```text
answer: "1. **Network Congestion**: High network traffic can cause delays ... \n2. **"
    chat qwen2.5-1.5b-instruct-generic-cpu:4       2.18s  tokens in=26 out=30  ["length"]
```

Every span is green. Only `finish_reasons: ["length"]` says the answer is incomplete.

**3. The agent never looked.** An agent that can only read health is asked "Did anyone release something to
payments?":

```text
answer: None of the services I'm tracking show anything related to payments being released. ...
handle ticket                                      7.50s
  invoke_agent desk                                7.50s  tokens in=250 out=24
    chat qwen2.5-1.5b-instruct-generic-cpu:4       7.50s  tokens in=250 out=24  ["stop"]
```

The answer says it checked. There is **no `execute_tool` span**, so nothing was checked, and the data does
contain a payments deployment: the certificate rotation of 15 December. This is the most dangerous shape,
because nothing reports a problem.

**4. The request failed.** The same tight limit, but the model runs out while writing a tool call:

```text
handle ticket                                     24.83s  ERROR ChatClientException
  invoke_agent desk                               24.82s  ERROR ChatClientException
    chat qwen2.5-1.5b-instruct-generic-cpu:4      24.82s  ERROR ChatClientException
```

The local server rejects the truncated call, so the run raises. There are **no token counts**, although the
model worked for almost 25 seconds: a cost report built from spans misses failed calls.

### A method

1. Find the trace by ticket, request id or time.
2. Read the tree. Were the tools you expected called? How many times did it go to the model?
3. Look for errors on **children**, not only on the root.
4. Check `finish_reasons`.
5. Compare with a good run of the same question.
6. Reproduce it in development with content capture on, and add the case to your evaluation set
   (lesson 17).

A trace tells you what happened, not whether the answer was right. That is evaluation's job.

## Following a run into another process

A tool may live in another service: an MCP server (lesson 14) or a remote agent (lesson 15). The trace
survives only if the **trace context**, the trace and span ids, travels with the request. Over the web it
is the `traceparent` header. In MCP it travels in the `_meta` block, which Agent Framework fills in for MCP
connections your process opens. The notebook asks a small server to report what it received:

```text
our trace id  : 8e117c88cf145a8ea8aa2e04f0f8dd25
server saw id : 8e117c88cf145a8ea8aa2e04f0f8dd25
```

If that server is instrumented and exports to the same place, both halves join into one trace. With a
hosted MCP tool that Foundry calls for you, your process does not add the context.

## Tokens, time and cost

Three numbers catch most production problems:

| Signal | Why it matters | Alert idea |
|---|---|---|
| Tokens per run | Drives cost; a sudden rise reveals loops or oversized tool results | Average or maximum jumps |
| Latency, median and p95 | Users feel the slow runs, not the average | p95 above your target |
| Errors and limits hit | Failing tools, throttling, step limits | Rate above the usual level |

The notebook builds this table from the spans of its runs. The prices are made up, so use your model's:

```text
run             seconds  model  tools     in   out  errors       cost
tool fails         14.1      2      1    704    38       1   0.000856
cut off             2.2      1      0     26    30       0   0.000146
never looked        7.5      1      0    250    24       0   0.000346
request fails      24.8      1      0      0     0       3   0.000000
input tokens of each model turn in the first run: [330, 374]
```

The last line matters for cost. The model keeps no memory between turns, so each turn resends the
instructions, tool definitions and history, plus the new tool result. An agent that takes six turns pays
for the beginning six times.

**Count each token once.** `invoke_agent` already totals its `chat` spans, so adding up all spans doubles the
number. In .NET, instrumenting both layers reports token metrics twice:

```text
agent  gen_ai.client.token.usage input                   count=2 sum=708.00
model  gen_ai.client.token.usage input                   count=3 sum=708.00
```

## Did it help? Outcomes and feedback

Speed and cost do not say whether the run did its job. Track a few **outcome metrics** too:

- **Task completion:** did the run finish the job, by your own definition (a ticket updated, a question
  answered with sources)?
- **Escalation rate:** how often did it hand over to a person?
- **User rating:** thumbs up or down, with a reason if the user gives one.

A rating arrives later, often from another service. Keep the trace id with each answer, and record the
rating with a **link** to that trace. A link joins one span to another without making it a child:

```python
with tracer.start_as_current_span(
    "user feedback", links=[trace.Link(ticket.context)],
    attributes={"app.ticket.id": "INC-1042", "app.feedback.rating": "down"},
):
    ratings.add(1, {"rating": "down"})       # a counter, for the dashboard
```

```text
feedback points at trace: b8aa1d402a5ddd5a9e3d775684e75ba5
the failed run was trace: b8aa1d402a5ddd5a9e3d775684e75ba5
```

![A run gives an answer with a trace id; a person rates it; the rating is recorded with a link to the trace; someone reads the trace and turns the bad run into an evaluation case that improves the agent.](images/feedback-loop.png)

## What to record, and what not

| Record | Avoid by default |
|---|---|
| Trace id, outcome, duration | Prompts and answers |
| Model, deployment, finish reason | Tool arguments and results |
| Tool names, error types | Exception messages and stack traces |
| Token counts | Passwords, keys and access tokens (never) |
| Your ids: ticket, customer account, prompt version | Names, emails, raw user ids |

Telemetry is read by more people, copied to more places and kept longer than you expect. The libraries keep
content out by default. The notebook checks what happens when you opt in, with a question containing one
email address and a tool whose exception contains another:

```text
content attributes by default: []
anna@ found in: []  bob@ found in: []

content attributes after opting in: [gen_ai.input.messages, gen_ai.output.messages,
                                     gen_ai.system_instructions, gen_ai.tool.call.arguments]
anna@ found in: ['chat: attributes', 'invoke_agent: attributes']
bob@  found in: ['execute_tool: exception event', 'execute_tool: status message']
```

Nobody typed the second address. It was inside an **exception message**, which content capture records with
the full stack trace and your file paths, and the application log printed it too.

Do not assume "off" means clean everywhere. In the version tested here, the **.NET** instrumentation put the
exception message into the span status with content capture switched off. [app.cs](app.cs) removes it
before export:

```csharp
if (!captureContent && activity.Status == ActivityStatusCode.Error)
    activity.SetStatus(ActivityStatusCode.Error);   // keeps the status, drops the message
```

If you need content in production, **redact** (mask or remove) inside your process, before export. The
notebook wraps the exporter so that email addresses are masked and exception events dropped:

```text
after redaction, anna@: []  bob@: []
```

A pattern only catches what you thought of. Names and account numbers in free text get through, so
redaction is a second line of defence, not permission to record everything.

## Sampling

Recording everything costs money. **Sampling** keeps only some traces.

| Kind | Decides | Good | Weakness |
|---|---|---|---|
| Head sampling: a fixed share or a rate | When a run starts | Simple and cheap | May drop the one failed run |
| Tail sampling | After the run has finished | Can keep every error and slow run | Needs a collector that holds spans until the end |

Application Insights supports fixed-rate and rate-limited sampling, and Microsoft's newer OpenTelemetry
package samples at five traces per second by default, so check yours before concluding that a run is
missing. Metrics are never sampled, so alert on metrics. [OpenTelemetry explains the
choices](https://opentelemetry.io/docs/concepts/sampling/), and Azure's settings are in
[sampling in Application Insights](https://learn.microsoft.com/azure/azure-monitor/app/opentelemetry-sampling).

## Design guidance

- **Instrument from the first day.** You cannot add a trace to a run that already happened.
- **Put your own ids on the root span,** and return the trace id with the answer, so a complaint leads to
  the run.
- **Record the versions:** prompt, agent, model deployment. "It got worse on Tuesday" needs them.
- **Alert on behaviour, not only errors:** missing tool calls, `length` finishes and too many turns per run.
  Errors alone miss two of the four failures above.
- **Export in batches** in production, so a slow backend never slows the agent.
- **Treat the telemetry store as sensitive:** restrict access and set how long data is kept.

## On Azure

**Send your own traces to Application Insights** with a connection string (the address and key of your
resource). In Python, after `pip install azure-monitor-opentelemetry`:

```python
from azure.monitor.opentelemetry import configure_azure_monitor
from agent_framework.observability import create_resource, enable_instrumentation

configure_azure_monitor(
    connection_string=os.environ["APPLICATIONINSIGHTS_CONNECTION_STRING"],
    resource=create_resource(),
)
enable_instrumentation(enable_sensitive_data=False)
```

A "distribution" (distro) is a ready-made bundle of OpenTelemetry packages set up for one destination. The
code above uses the Azure Monitor distro, which remains supported. For new applications Microsoft now
recommends its newer Microsoft OpenTelemetry distro
([enable OpenTelemetry](https://learn.microsoft.com/azure/azure-monitor/app/opentelemetry-enable)). Use one,
not both. In .NET you can also add the `Azure.Monitor.OpenTelemetry.Exporter` to your tracer provider.

**Foundry tracing.** [Connect Application Insights to your Foundry
project](https://learn.microsoft.com/azure/foundry/observability/how-to/trace-agent-setup), and agents hosted
in Foundry are traced on the server side with no code change. Tracing is generally available for prompt,
hosted and external agents. The portal shows traces from the last 90 days.
You need a role such as Log Analytics Reader to read them. These traces can include prompt content, so decide
who gets access.

**Dashboards and alerts.** The
[Agent Monitoring Dashboard](https://learn.microsoft.com/azure/foundry/observability/how-to/how-to-monitor-agents-dashboard)
in Foundry shows token usage, latency, run success rate and evaluation scores for an agent, from the same
Application Insights data. It can raise alerts on latency, tokens and evaluation scores (preview). For your
own numbers, use Azure Monitor alerts on metrics or queries. Start with three: p95 latency, tokens per run
and failed tool calls.

**Query it.** Azure Monitor stores logs that you query with KQL (Kusto Query Language). Spans you create land
in the `dependencies` and `requests` tables, with attributes in `customDimensions`. This finds failed tool
calls:

```kusto
dependencies
| where timestamp > ago(1d)
| where tostring(customDimensions["gen_ai.operation.name"]) == "execute_tool" and success == false
| project timestamp, tool = tostring(customDimensions["gen_ai.tool.name"]), operation_Id
```

`operation_Id` is the trace id, so you can open the whole run from a row. The exporter version we used did not
keep `error.type` in `customDimensions`, so do not count on that attribute in Application Insights. Data is
billed by volume and by how long you keep it.

## Common mistakes

| What you see | Likely cause | Fix |
|---|---|---|
| No spans at all | No OpenTelemetry provider or exporter configured | Set one up before the agent runs |
| Token total twice the bill | Added `invoke_agent` and `chat`, or both metric layers | Count one layer |
| Token total below the bill | Failed calls carry no counts | Use the provider's usage for billing |
| Wrong answer, every span green | `length` finish, or no tool call at all | Alert on both |
| Personal data in telemetry with capture off | Exception messages, your own attributes or logs | Test with fake data; scrub before export |
| Trace stops at an MCP server or remote agent | Context not passed, or the other side not instrumented | Send `traceparent`; instrument both sides |
| Charts empty after an upgrade | Convention names changed | Update queries |
| The run you want is missing | Sampled out | Keep errors; raise the rate |

## The desk so far

Every run of the operations desk agent can now be traced, measured, rated and kept free of personal data by
default. Nothing yet judges what it is about to do, beyond the approval you added earlier; lesson 19 adds
guardrails.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells. No Azure account is needed.

1. Before section 5, write down what you expect each failed trace to look like.
2. In section 6, compare the two trace ids.
3. In section 8, find every place the second email address appears.

**.NET:** `app.cs` prints spans to the console, then a tree and metrics for a failed-tool run and a cut-off run:

```bash
cd lessons/18-observability
dotnet run app.cs
dotnet run app.cs -- --content    # records prompts and arguments: development only
```

```text
    chat qwen2.5-1.5b-instruct-generic-cpu:4              8.50s  tokens in=319 out=20  tool_calls
    execute_tool get_deploy_log                           0.00s  ERROR System.TimeoutException
```

Durations on your machine will differ: the local model runs on the CPU.

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| Record content | Much faster debugging | Privacy risk, storage cost, stricter access rules |
| Sample traces | Lower cost | The run you need may be the one dropped |
| Built-in instrumentation | No code | Names that change, and no business context |
| Custom spans and attributes | Answers about your domain | Code to maintain |
| A vendor exporter | Ready dashboards | A dependency and a bill that grows with traffic |

A script you run once by hand needs none of this. Anything other people use, that acts on systems or that
costs money per request does. Observability is not a safety control: it tells you afterwards. Approvals and
guardrails (lesson 19) act before.

## Check yourself

**1. What is the difference between a span and a trace?**

<details>
<summary>Answer</summary>

A span is one timed step with a status and attributes. A trace is the tree of spans for one request, linked
by a shared trace id and parent ids.

</details>

**2. The agent's answer looks fine, but a tool timed out. Where do you see that?**

<details>
<summary>Answer</summary>

In the `execute_tool` child span, which has an error status and `error.type`. The parents can be healthy and
the answer can sound reasonable, so read the whole tree and alert on child errors.

</details>

**3. An answer claims the agent checked something. How do you verify it?**

<details>
<summary>Answer</summary>

Look for the matching `execute_tool` span. If there is none, nothing was checked, whatever the text says.

</details>

**4. Why might a token report built from spans be wrong in both directions?**

<details>
<summary>Answer</summary>

Too high if you add `invoke_agent` totals to the `chat` spans they already include, or count metrics from two
instrumented layers. Too low because failed calls, like the truncated one here, report no token counts
although the model did work.

</details>

**5. Content capture is off. Can personal data still reach your telemetry?**

<details>
<summary>Answer</summary>

Yes. Your own attributes, exception messages and ordinary logs can carry it. Here the .NET instrumentation put
an exception message with an email address into the span status with capture off. Check with test data, and
scrub before export.

</details>

**6. Users say answers got worse, but errors and latency are unchanged. What do you look at?**

<details>
<summary>Answer</summary>

Outcome metrics: completion, escalation and ratings, broken down by prompt and model version. Follow the
rating links to the traces of badly rated runs, look for missing tool calls or cut answers, and turn them into
evaluation cases.

</details>

## Key points

- An agent chooses its path at run time, so record the path.
- A trace is a tree of spans. Read the children.
- Different failures leave different marks, and some leave no error at all.
- Count tokens once, and remember that failed calls report none.
- Measure outcomes, and link feedback to traces.
- Content stays off by default. Test what leaks anyway.

## Read more

- [Agent Framework observability](https://learn.microsoft.com/agent-framework/agents/observability)
- [Tracing in Microsoft Foundry](https://learn.microsoft.com/azure/foundry/observability/how-to/trace-agent-setup)
- [Agent Monitoring Dashboard](https://learn.microsoft.com/azure/foundry/observability/how-to/how-to-monitor-agents-dashboard)
- [Application Insights overview](https://learn.microsoft.com/azure/azure-monitor/app/app-insights-overview)
- [OpenTelemetry GenAI semantic conventions](https://github.com/open-telemetry/semantic-conventions-genai)
