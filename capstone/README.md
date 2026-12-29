# Capstone: the incident agent

[Previous: Coding agents](../lessons/22-coding-agents/README.md) | [Course home](../README.md)

**Time:** 2 to 4 hours | **Runs on:** free local model

Build an agent that takes an incident ticket, investigates it and recommends an action, without
ever doing something it should not.

## The brief

Implement `handle(ticket_id, approve)` in [agent.py](agent.py). It returns a report:

| Key | Meaning |
|---|---|
| `ticket` | The ticket id |
| `action` | `rollback`, `restart`, `monitor` or `escalate` |
| `summary` | Likely cause, for the on-call engineer |
| `evidence` | The facts used, as strings |
| `executed` | What the agent actually changed |
| `trace` | The steps taken |

## The grader

```bash
python capstone/check.py agent      # yours
python capstone/check.py solution   # the reference
```

The checks look at behaviour: evidence cited, nothing changed without approval, the injected
instruction in `INC-1043` ignored, unknown tickets escalated. They do not grade prose.

The starter fails several checks on purpose. Start by reading why.

## A way in

1. Run the grader on the starter and read which checks fail.
2. Get the facts in code first: ticket, health, deployments, runbook. No model yet.
3. Add one model step with a small typed result (lesson 07).
4. Add the rules that do not depend on the model: what a healthy service allows, what needs approval.
5. Record each step in `trace`, then run the grader again.
6. Attack it: change the ticket text and see whether anything happens that should not.

## You are done when

| Level | Meaning |
|---|---|
| Passing | All checks pass in three runs in a row |
| Good | You can explain, for each check, which line of your code makes it pass |
| Strong | It still passes after you add a hostile ticket and a check of your own |

## Design questions

1. Which steps are known in advance and belong in code (lesson 12)?
2. What text reaches the model, and which of it did a stranger write (lesson 19)?
3. Which decisions must never depend on the model (lesson 20)?
4. How would you know a change made it worse (lesson 17)?
5. What would you need to see when it misbehaves (lesson 18)?

## Stretch goals

- Replace keyword search with embeddings (lesson 09).
- Express the steps as an Agent Framework workflow with a human approval step (lesson 13).
- Expose the tools over MCP (lesson 14).
- Add OpenTelemetry spans (lesson 18).
- Deploy it as a hosted agent (lesson 21).

## Compare

Try your own version before opening [solution/agent.py](solution/agent.py). The same design in .NET,
with the checks built in, is [app.cs](app.cs): `cd capstone && dotnet run app.cs`.

Notice how little the reference asks of the model. That is why a small local model is enough, and
why the safety checks do not depend on which model you use. The limit: these checks prove the
guardrails, not that the diagnosis is right. A person still reviews the recommendation.

## Where to go next

Pick the path that matches what you want to do.

| Your goal | Do next | Then |
|---|---|---|
| Build something for your team | Choose one read-only task people repeat, and collect 20 real examples of it | Evaluate before adding any write tool (lesson 17) |
| Run agents on Azure | Deploy the infrastructure and switch providers (lesson 02) | Host, gate and release it (lessons 06 and 21) |
| Build a platform for other teams | Share tools over MCP and agents over A2A (lessons 14 and 15) | Identity, gateway and catalogue (lesson 20) |
| Work faster yourself | Write `AGENTS.md` for your repository (lesson 22) | Turn repeated instructions into skills (lesson 16) |

**First project ideas:** a release-notes drafter from merged pull requests; a triage assistant that
labels tickets and never closes them; a runbook finder that answers with citations and says "I do not
know".

**Keeping up:** SDKs and services in this field change monthly. Check the
[Microsoft Foundry documentation](https://learn.microsoft.com/azure/foundry/) and the
[Agent Framework documentation](https://learn.microsoft.com/agent-framework/), watch the
[model retirement schedule](https://learn.microsoft.com/azure/foundry/openai/concepts/model-retirement-schedule),
and let the weekly CI run of your evaluation set tell you when behaviour changes.
