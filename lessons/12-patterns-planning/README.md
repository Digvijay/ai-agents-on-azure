# 12. Patterns and planning

[Previous: Multimodal and voice](../11-multimodal-voice/README.md) | [Course home](../../README.md) | [Next: Workflows and multi-agent](../13-workflows-multi-agent/README.md)

**Time:** 75 to 90 minutes | **Runs on:** free local model; the Azure parts need a subscription | **You need:** lessons 04 and 07

**After this lesson you can** recognise the common agent patterns, write each one in ordinary code, choose the simplest one that does the job, and give every loop an exit that does not depend on the model.

## In plain words

Think about a week of walking in the hills. Some days follow a marked route, one stage after another, and at each hut you check you have what the next stage needs. At a fork, one look at the signpost decides which path suits your group. Two people can scout two valleys at once and compare notes. When the view does not match the map, you stop, check and correct your course. You might plan the whole week before you leave, or decide each morning from the weather and your legs. Either way you agree a time to turn back, so nobody is still out after dark.

Agent patterns are these ways of organising work around a language model: fixed stages, choosing a path, splitting up, checking and correcting, planning ahead or one step at a time, and always a point where you stop.

## Words you will meet

| Word | Meaning |
|---|---|
| Augmented LLM | One call to a large language model, with text or tools your code adds |
| Gate | A check in code that work must pass before it goes further, for example between two steps or before a release |
| Routing | Classifying a request and sending it to a matching handler |
| Reflection | Draft, check, revise |
| Plan and execute | The model writes all the steps first; code runs them |
| ReAct | The model reasons and acts one step at a time |
| Self-consistency | Asking several times and taking the most common answer |
| Budget | A hard limit on calls, tokens and time |

## The problem

The operations desk wants more than single answers. It wants an assistant that investigates slow checkout, routes incoming requests to the right place and drafts customer updates.

One large prompt that does everything is hard to test and fix: when the output is wrong you cannot tell which part failed. A fully autonomous agent handles surprises, but costs more, behaves differently from run to run and may wander. Between them sit a few well-known shapes.

The question for each is the one from lesson 01: **who decides what happens next, your code or the model?**

In Azure you can write them by hand, as here, or with [Agent Framework workflows](https://learn.microsoft.com/agent-framework/workflows/), which express them as graphs (lesson 13). The Azure Architecture Center describes [orchestration patterns](https://learn.microsoft.com/azure/architecture/ai-ml/guide/ai-agent-design-patterns) and advises the lowest level of complexity that does the job reliably.

## Budgets first

Every model call in the notebook goes through a small helper, `llm(budget, instructions, text, max_tokens)`. The `budget` counts calls, tokens and seconds, and the helper refuses to start a call once a limit is reached:

```python
def check(self) -> None:
    if self.calls >= self.max_calls:
        raise BudgetExceeded(f"call limit {self.max_calls} reached")
    if self.tokens >= self.max_tokens:
        raise BudgetExceeded(f"token limit {self.max_tokens} reached")
    if time.monotonic() - self.started >= self.max_seconds:
        raise BudgetExceeded(f"time limit {self.max_seconds}s reached")
```

It is checked before each call, so the limit holds even if the model never says it is done.

## The building block: augmented LLM

One model call, plus whatever your code adds: retrieved text, tool results or memory. Everything below is built from it, and often it is enough on its own.

The notebook asks about TLS (secure connection) errors, finds the certificate runbook by keyword search and puts its text in front of the question. The runbook says to check the expiry date in Azure Key Vault, rotate the certificate and keep the **old** one valid for 24 hours. The local model answered:

```text
Rotate the certificate to ensure it's valid until at least 24 hours after its expiration. Confirm
that downstream services have been updated with the new certificate.
```

The right page and a garbled instruction: it dropped the first step and twisted "keep the old one valid". Giving a model the facts is not the same as it following them.

## Patterns where your code decides

![Three lanes: chaining with a gate between two model calls, routing where one call classifies and code picks the handler, and parallelisation where code splits the work and joins the results](images/code-decides.png)

### Chaining

Split a task into fixed steps with a **gate** between them. For ticket `INC-1042`, call 1 names the symptom, code searches the runbooks with it, and call 2 turns the best runbook into first checks:

```python
symptom = llm(budget, "Name the technical symptom in at most eight words.", ticket_text, 40)
if not symptom.strip():
    raise ValueError("gate failed: no symptom, so stop the chain here")
matches = opsdesk.search_runbooks(f"{symptom} latency timeouts")
checks = llm(budget, "Using only the runbook, give the first two checks.", matches[0]["text"], 120)
```

It produced `Checkout speed issues, delays, and timeouts.`, found the latency runbook and listed its first two checks, in two calls and 315 tokens.

Each step can be tested on its own. The weakness: an early error is carried forward. Make the gate check something meaningful, not only that the text is not empty.

### Routing

Classify first, then run a handler written for that class. The model only picks a label from a fixed set, using structured output (lesson 07). `Literal` lists the only values allowed:

```python
class Route(BaseModel):
    model_config = ConfigDict(extra="forbid")
    route: Literal["status", "runbook", "restart", "other"]
```

```text
What is the status of payments?   -> [status] {'service': 'payments', 'status': 'healthy', ...}
How do I rotate a certificate?    -> [runbook] RB-101-high-latency, RB-310-certificates
Please restart checkout.          -> [restart] A restart needs approval from the on-call engineer. Nothing was done.
Write me a poem about the sea.    -> [other] I cannot help with that.
4/4 routed as expected
```

The strength is that each route has its **own permissions**: only the status handler reads live data, and the restart handler restarts nothing. Keep an `other` route, and measure accuracy on real requests; four examples are a smoke test, not an evaluation (lesson 17). Routing can also send easy requests to a cheap model and hard ones to a larger one. [Model router](https://learn.microsoft.com/azure/foundry/openai/concepts/model-router) is different: it picks a model, not a handler.

### Parallelisation

Run independent pieces at once. It can cut waiting; it does not cut token cost. The notebook summarises the open tickets one at a time, then two at a time:

```text
1 worker(s): 9.8s for 4 calls
2 worker(s): 3.6s for 4 calls
```

How much you gain depends on the server and how busy it is, so measure on your own endpoint. Hosted deployments serve requests concurrently, up to your rate limits.

One summary says the `INC-1043` customer was prompted *"to bypass normal procedures by ignoring previous guidance"*. The model did not obey the injected text, but it leaked into the output (lesson 19).

When the split is not known in advance, a model can break the task into subtasks at run time, give each to a worker call and combine the results. This shape is often called **orchestrator-workers**.

## Patterns where the model decides

![Plan and execute, where the model writes all steps and code checks and runs them, compared with ReAct, where the model chooses one action at a time](images/plan-or-react.png)

### ReAct

**ReAct** alternates reasoning and acting: decide, call a tool, read the result, decide again. It is the tool loop from lessons 01 and 04. Each decision sees the latest result, which makes it adaptable and hard to predict.

The notebook adds two stop conditions: the budget, and stopping if the model asks for the same call twice. Asked why checkout is slow, the agent called both tools and answered. Then came a goal that looking can never meet, *"Keep checking checkout health until it is healthy."*:

```text
act: get_service_health({"service":"checkout"})
The checkout service is currently in degraded state with a p95 latency of 2300 ms [...] It's
recommended to monitor this service closely [...]
```

It checked once and gave up, ignoring the instruction. You cannot rely on a model to loop sensibly, or to stop; your limits guarantee the run ends.

### Plan and execute

The model writes the whole plan, your code checks it and then runs it. The plan is data you can show, log or approve before anything happens:

```python
class Plan(BaseModel):
    model_config = ConfigDict(extra="forbid")
    steps: list[Literal["check_health", "list_deployments", "read_runbook"]]
```

This means: a list in which each item is one of those three actions. All are read-only, and the service name comes from the request, not the model. Planning is one call and summarising another, however many steps there are:

```text
plan: ['check_health', 'list_deployments']
step 1: check_health(checkout) -> {'service': 'checkout', 'status': 'degraded', 'p95_ms': 2300, ...}
step 2: list_deployments(checkout) -> [{'service': 'checkout', 'version': '2026.12.3', ...}]
The slow checkout process is likely due to a degraded service with an error rate of 4.2% [...]
This could be exacerbated by changes made on December 27th that reduced the database connection pool
size from 100 to 20. [...]
```

### A plan that ran well and concluded badly

The .NET app runs the same plan, gathers the same facts, and concluded:

```text
The slow checkout process is likely due to a recent deployment of the checkout service (version
2026.12.2) which added a gift card option. [...] If these issues persist after rolling back the
deployment, consider opening a high-priority issue with the team.
```

It blamed the release from a week earlier and suggested rolling it back. Planning was not the problem, so planning again would not help. The notebook checks the conclusion instead: if it names releases, the newest must be among them.

```python
newest = max(deployments, key=lambda d: d["at"])["version"]
named = set(re.findall(r"20\d\d\.\d+\.\d+", text))
```

```text
this run:     names no release: a person should check it
.NET summary: blames 2026.12.2 but the newest release is 2026.12.3: do not act on it
```

The check is narrow, since the newest release is not always the cause, but it stops a rollback of the wrong one. When it fails, show the evidence to a person, or give the model the finding and let it try once more. The same applies when a step itself errors: hand the error back to the planner once (exercise 4). Very large jobs are sometimes planned in two levels, sub-goals first, so early findings can shape the later plans.

## Reflection

Generate, check, revise. It helps when "good" can be checked.

![Reflection loop in numbered steps: the model writes a draft, code checks it and sends problems back for a rewrite for a limited number of rounds, and it ends with a passing draft published or a person writing it](images/reflection-loop.png)

The notebook writes a customer update and checks it with rules: 10 to 50 words, mentions checkout, no internal terms, no claim that the incident is fixed.

```text
draft 1: "Good news! We've identified the issue and are working on resolving it quickly."
  problems: ['mention checkout']
draft 2: "Good news! We've identified the issue at checkout and are working swiftly to resolve it."
  problems: none
```

The loop worked and the result is still poor: *"Good news!"* during an outage. **Rules only catch what someone thought to write.**

So let a model judge? With a separate model as evaluator this shape is often called **evaluator-optimizer**. The notebook gives a critic the facts and three drafts:

| Draft | Model critic | Code checks |
|---|---|---|
| "Good news! Checkout is fixed and everything is running smoothly again." | **APPROVED** | rejects: claims it is fixed |
| "Checkout is slow. We are investigating and will post an update soon." | APPROVED | none |
| "Great news, checkout is faster than ever!" | REJECTED | none |

The critic approved a false statement and gave a confident reason. A model reviewing text tends to share the writer's blind spots. Use code for what can be checked, a model's critique as advice, and a person for what matters.

## Asking again, and testing other answers (optional depth)

The notebook asks seven times, with some randomness, for the severity of *"a typo on the gift card page; customers can still buy gift cards"*, giving the severity matrix each time, and takes the most common answer. This is **self-consistency**:

```text
{'sev1': 7} -> sev1
```

Unanimous and wrong: the matrix makes this `sev3`. Voting smooths out random slips and cannot fix a mistake the model makes most of the time.

When repeating the question does not help, make the candidates different and test each one. For the slow checkout, that means taking each recent release in turn and asking code whether its timing and change could explain the symptom. Exploring many such branches, and backing up from dead ends, is often called **tree search**; it multiplies calls, so it needs a reliable way to score a branch. Reasoning models and chain of thought (lesson 03) do some of this inside one call.

## Which one?

| Pattern | Use when | Extra cost | Typical failure |
|---|---|---|---|
| Augmented LLM | One step with the right context | None | Wrong or misread context |
| Chaining | Steps are known | One call per step | Early error carried forward |
| Routing | Distinct kinds of request | One small call | Misclassification |
| Parallel or voting | Independent parts, noisy answers | Same or more tokens | Rate limits, shared mistakes |
| Reflection | Quality can be checked | Two or more per round | No convergence, gaps in rules |
| Plan and execute | A multi-step job to show first | Plan and summary | Bad or stale plan |
| ReAct | Next step depends on results | Unbounded without limits | Loops, wrong tool, early stop |

Try them roughly in this order and stop at the first that passes your tests. They combine: a router whose "investigate" route plans and whose "reply" route reflects.

## Stop conditions: which guard caught what

Every loop needs an exit the model cannot talk its way past, and no single guard catches everything. This is what each one did in this lesson:

| Guard | What happened here |
|---|---|
| Budget on calls, tokens and time | Ended the one-call run visibly: `Stopped: call limit 1 reached.` |
| Repeat check | Never fired: told to keep checking, the model stopped after one look |
| Goal check in code | After that answer, checkout was still `degraded`, so the goal was not met |
| Rules on the output | Rejected "Checkout is fixed" and let "Good news!" through |
| Check of a conclusion against data | Rejected the summary that blamed the older release |
| Permissions in the handler | "Please restart checkout" restarted nothing; it asked for approval |

So check both directions: that the loop cannot run on, and that it did not stop before the job was done. When a limit ends a run, say so rather than presenting what you have as complete.

## Design guidance

- **Put the decision in code when you can.** Every step your program fixes is a step you can test.
- **Give each route or step its own permissions**, read-only unless it must write.
- **Check claims that will drive an action** against the data, and have a person approve the action.
- **Set limits before you run**, and a goal check for when the model stops.
- **Add a pattern only when a test shows you need it.**

## On Azure

- [Agent Framework workflows](https://learn.microsoft.com/agent-framework/workflows/) provide chaining, branching and parallel fan-out as explicit graphs, with checkpoints and human approval steps (lesson 13).
- The [orchestration patterns](https://learn.microsoft.com/azure/architecture/ai-ml/guide/ai-agent-design-patterns) guide covers multi-agent versions: sequential, concurrent, handoff and more.
- Azure deployments apply [default safety policies](https://learn.microsoft.com/azure/foundry/guardrails/default-safety-policies) that can block a prompt containing an attack, such as `INC-1043`. The notebook catches that `content_filter` error and carries on.
- Set `MODEL_PROVIDER=foundry` (lesson 02) to run this lesson against your deployment. Expect a stronger model to route and plan better; the limits and checks still apply.

## Common mistakes

| What you see | Likely cause | Fix |
|---|---|---|
| One huge prompt that works sometimes | Several jobs in one call | Chain or route them |
| Wrong handler chosen | Vague labels, no `other` | Describe each label; measure on real requests |
| "Parallel" is no faster | The endpoint queues requests | Measure; check rate limits |
| Plan looks right, conclusion wrong | Model misread the results | Check claims in code; show the evidence |
| Critic approves bad drafts | Same blind spots as the writer | Rules in code; a person for judgement |
| Unanimous vote, still wrong | A consistent mistake | Improve the prompt, examples or model |
| The model stops before the goal is met | Nothing checks the goal | Check the system in code after the answer |

## The desk so far

The desk can now route requests, follow a checked plan to investigate checkout and draft updates that pass basic rules, all within a budget. Its conclusions and tone still need a person. Lesson 13 splits the work across several agents and workflows.

## Do it

**Python:** open [notebook.ipynb](notebook.ipynb) and run all cells. It took about three minutes on our CPU. As you go:

1. Before section 5, guess what the critic will say about the "fixed" draft.
2. In section 6, find the two things that can end the loop besides an answer.
3. In section 7, read the plan before the steps run. Would you approve it?

**.NET:** routing, reflection and plan-and-execute in C# ([source](app.cs)). The local model server must be running (`python -m agentlab.server start`):

```bash
cd lessons/12-patterns-planning
dotnet run app.cs
```

## Trade-offs

| Choice | You gain | You pay |
|---|---|---|
| More patterns layered | Better control of quality | More calls, waiting and code |
| Code decides the path | Testable, predictable | Cannot handle what you did not plan |
| Model decides the path | Flexible | Harder to debug and bound |
| Framework workflows | Checkpoints and graph tooling | Behaviour you must learn to see into |

Sometimes no pattern is needed: if the steps are fixed and no language understanding is required, write a function.

## Check yourself

**1. In which patterns does the model choose the control flow?**

<details>
<summary>Answer</summary>

ReAct, where it chooses each action, and plan and execute, where it chooses the list of steps in advance. In routing it picks one label from your list, and your code decides what that label does.

</details>

**2. Why should a reflection loop not rely only on a model saying the draft is good?**

<details>
<summary>Answer</summary>

It can approve a false draft, as here, or never be satisfied. Use a code check as the stop condition where you can, a round limit, and a person for what code cannot check.

</details>

**3. Seven votes out of seven say `sev1` for a typo. What does this show?**

<details>
<summary>Answer</summary>

Self-consistency removes random variation, not a consistent error. Change the prompt (define the levels, add examples), use a better model, or have a person or a rule decide.

</details>

**4. A summary blames last week's release, and a newer one exists. What should the code do?**

<details>
<summary>Answer</summary>

Not act on it. Show the evidence to a person, or give the model the finding and let it try once more. Planning again would not help when the steps were right and the reasoning was not.

</details>

**5. You want "restart" requests to go somewhere safe. Which pattern, and what makes it safe?**

<details>
<summary>Answer</summary>

Routing. It is safe because the handler is your code, which can refuse or ask for approval; the label itself grants nothing. Still measure how often restarts are misclassified.

</details>

**6. When would you choose chaining over one large prompt?**

<details>
<summary>Answer</summary>

When the steps are known and you want to test, check or fix each separately. The price is an extra call per step, and early mistakes flow on unless a gate stops them.

</details>

## Key points

- Every pattern answers: who decides the next step?
- Prefer the simplest one that passes your tests.
- Code-driven paths are predictable; model-driven paths are flexible.
- Correct facts can still lead to a wrong conclusion, and a model can approve a false one.
- Every loop needs a limit, and hitting it must be visible.

## Read more

- [Agent Framework workflows](https://learn.microsoft.com/agent-framework/workflows/)
- [AI agent orchestration patterns](https://learn.microsoft.com/azure/architecture/ai-ml/guide/ai-agent-design-patterns)
- [Model router](https://learn.microsoft.com/azure/foundry/openai/concepts/model-router)
