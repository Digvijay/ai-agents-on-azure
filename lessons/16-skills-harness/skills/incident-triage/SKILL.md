---
name: incident-triage
description: Triage an operations desk incident. Use when a service is slow, failing or degraded, or when asked for a severity or a handoff note.
license: MIT
metadata:
  owner: operations-desk
  version: "1.0"
---

# Incident triage

Follow these steps in order. Use tools for facts. Never guess a number.

1. Get the health of the affected service.
2. Get its recent deployments. A deployment shortly before the problem is the first suspect.
3. Choose a severity with the table in `references/severity-matrix.md`.
4. Write the handoff note with the layout in `assets/handoff-note.md`.

## Rules

- A rollback or restart needs approval from the on-call engineer. Propose it; do not perform it.
- If a fact is missing, write "unknown".
