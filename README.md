# Azure AI Agent Engineer

A hands-on course for software engineers who want to build AI agents with Microsoft and Azure.
No machine learning background needed. 22 lessons and a capstone, each with a Python notebook and a
.NET 10 app. Most of it runs on a **free model on your own machine**, inside a dev container.

![Course map in six stages: foundations, knowledge, orchestration, trust, ship and the capstone, each adding a capability to one operations desk agent.](images/course-map.png)

## How each lesson works

- **Plain words first.** Every chapter opens with an everyday explanation and the new terms, so you can
  stop there or keep going.
- **Then the real thing.** The actual messages, code and results, including the failures.
- **Run it.** A notebook for Python and a single file app for .NET.
- **Check yourself.** Questions with answers you can unfold.
- **A [glossary](GLOSSARY.md)** of every term, linked to the lesson that introduces it.

## Choose your path

| If you are | Read | About |
|---|---|---|
| New to agents | All lessons in order, then the capstone | 30 hours |
| Short of time, need the essentials | 01 to 05, 07, 08, 09, 17, 19, then the capstone | 16 hours |
| Already building agents, moving to Azure | 01, 02, 05, 06, 10, 18, 20, 21. Open 04, 09, 14, 17 or 19 if a lesson assumes something new to you | 10 hours |
| A .NET developer | Any path: run `app.cs` instead of the notebook | Same |

## Start

**GitHub Codespaces** (nothing to install): choose **Code > Codespaces > Create codespace** and pick a
machine with at least 4 cores and 16 GB of memory.

**Local**: open the folder in VS Code with Docker and the Dev Containers extension, then choose
**Reopen in Container**.

The first start takes around 10 to 15 minutes: it installs packages and downloads about 2.3 GB of
models. Then:

```bash
# Python: open any lessons/NN-name/notebook.ipynb and run all cells
# .NET:
cd lessons/04-tools
dotnet run app.cs
```

## Lessons

The course starts on Azure: the platform first, then each capability you build on it.

### Part 1. Azure AI foundations

| # | Lesson | You learn |
|---|---|---|
| 01 | [Agents on Azure](lessons/01-agents-on-azure/README.md) | The Azure AI stack, what an agent is, your first one |
| 02 | [Foundry projects and models](lessons/02-foundry-projects-models/README.md) | Resources, deployments, keyless access |
| 03 | [Models](lessons/03-models/README.md) | Tokens, sampling, choosing and calling models |
| 04 | [Tools and function calling](lessons/04-tools/README.md) | The tool loop, by hand |
| 05 | [Microsoft Agent Framework](lessons/05-agent-framework/README.md) | Agents, sessions, middleware, approvals |
| 06 | [Foundry Agent Service](lessons/06-foundry-agent-service/README.md) | Prompt agents and hosted agents |

### Part 2. Knowledge and context

| # | Lesson | You learn |
|---|---|---|
| 07 | [Structured output](lessons/07-structured-output/README.md) | Typed results you can trust a little more |
| 08 | [Memory and context](lessons/08-memory-context/README.md) | What the model sees, and what it remembers |
| 09 | [Agentic RAG](lessons/09-agentic-rag/README.md) | Retrieval the agent can judge and retry |
| 10 | [Foundry IQ](lessons/10-foundry-iq/README.md) | Managed knowledge retrieval on Azure |
| 11 | [Multimodal and voice](lessons/11-multimodal-voice/README.md) | Images and speech |

### Part 3. Orchestration and interoperability

| # | Lesson | You learn |
|---|---|---|
| 12 | [Patterns and planning](lessons/12-patterns-planning/README.md) | Routing, reflection, planning, budgets |
| 13 | [Workflows and multi-agent](lessons/13-workflows-multi-agent/README.md) | Graphs and orchestration patterns |
| 14 | [Model Context Protocol](lessons/14-mcp/README.md) | Tools as a shared protocol |
| 15 | [Agent2Agent](lessons/15-a2a/README.md) | Agents calling other agents |
| 16 | [Skills and the harness](lessons/16-skills-harness/README.md) | Reusable expertise, long-running agents |

### Part 4. Trust

| # | Lesson | You learn |
|---|---|---|
| 17 | [Evaluation](lessons/17-evaluation/README.md) | Tests, judges and CI gates |
| 18 | [Observability](lessons/18-observability/README.md) | Traces with OpenTelemetry |
| 19 | [Safety and guardrails](lessons/19-safety-guardrails/README.md) | Prompt injection and defence in depth |
| 20 | [Identity and governance](lessons/20-identity-governance/README.md) | Who the agent is and what it may do |

### Part 5. Ship

| # | Lesson | You learn |
|---|---|---|
| 21 | [Deploy and operate](lessons/21-deploy-operate/README.md) | Hosting, CI/CD, cost |
| 22 | [Coding agents](lessons/22-coding-agents/README.md) | AGENTS.md, skills and the Copilot SDK |

**[Capstone](capstone/README.md):** build an incident agent and grade it by its behaviour.

Read in order if agents are new to you. Every lesson uses one scenario: a fictional Contoso cloud
operations desk with services, tickets and runbooks ([data](data/opsdesk.json)). Unsure about a
word? See the [glossary](GLOSSARY.md).

**You do not need an Azure subscription to finish the course.** Lessons about Azure services explain
them in full, run what can run offline, and use your subscription only if you configure one.

## Models and cost

| Choice | Cost | Set up |
|---|---|---|
| Foundry Local, `qwen2.5-1.5b` (default) | Free | Nothing |
| Your Microsoft Foundry deployments | Billed to your subscription | Copy `.env.example` to `.env`, set `MODEL_PROVIDER=foundry` |

The local model is small and runs on CPU. It is slower than a cloud model and will sometimes pick the
wrong tool or misread a date. The lessons are written so that this is visible and safe. Use Foundry
when you want to judge answer quality.

GitHub personal accounts include a monthly Codespaces allowance; a 4-core machine uses it twice as
fast as a 2-core one. Check [the current quota](https://docs.github.com/en/billing/concepts/product-billing/github-codespaces)
and stop or delete your codespace when you finish.

## Layout

```
lessons/NN-name/   README.md, notebook.ipynb, app.cs
capstone/          starter, reference solution, grader
shared/            model and scenario helpers for Python and .NET
data/              fictional operations desk data and runbooks
infra/             Bicep for the Azure lessons
scripts/           run notebooks, check the repository
```

## Troubleshooting

- **The model server is not running:** `python -m agentlab.server start`. Log: `~/.agentlab/server.log`.
- **Memory runs short after many lessons:** the model server grows with use, from about 2 GB to 6 GB. Restart it:
  `python -m agentlab.server stop && python -m agentlab.server start`.
- **`az` is not found (Azure lessons):** `python scripts/install_azure_cli.py`.
- **Very slow replies:** use a larger machine, or switch to Foundry.
- **A lesson behaves differently for you:** models vary. Run it again, then read the lesson's trade-offs.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). This is a community learning project, not official Microsoft
documentation.

## License

[MIT](LICENSE). The software that the lessons install has its own licenses.
