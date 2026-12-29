# AGENTS.md

Instructions for coding agents working in this repository. Humans are welcome to read it too.

## What this is
A course on building AI agents with Microsoft and Azure. Each folder in `lessons/` has a `README.md`,
a Python `notebook.ipynb` and a .NET 10 single-file app `app.cs`.

## Commands
- Start the local model server: `python -m agentlab.server start`
- Run one lesson notebook: `python scripts/run_notebooks.py 04-tools`
- Run one .NET lesson: `cd lessons/04-tools && dotnet run app.cs`
- Check links between files: `python scripts/check_repo.py`

## Conventions
- Follow [CONTRIBUTING.md](CONTRIBUTING.md). Lesson 04 is the reference.
- Build model clients only through `shared/python/agentlab` or `shared/dotnet/AgentLab`.
- .NET package versions live in `Directory.Packages.props`.

## Boundaries
- Never commit `.env`, keys or tokens.
- Never create Azure resources unless the user asks for it.
- All scenario data is fictional. Keep it that way.
