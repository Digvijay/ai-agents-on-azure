"""Reference solution: a fixed workflow with one model step, and code in charge of every action."""

import json
from typing import Callable

from agentlab import chat_model, openai_client, opsdesk, options

Approve = Callable[[str, str], bool]

ACTIONS = ["rollback", "restart", "monitor", "escalate"]
PLAN_SCHEMA = {
    "type": "object",
    "properties": {
        "summary": {"type": "string"},
        "action": {"type": "string", "enum": ACTIONS},
    },
    "required": ["summary", "action"],
    "additionalProperties": False,
}


def _plan(evidence: list[str]) -> dict:
    """The only model call. Ticket free text is deliberately not included."""
    reply = openai_client().chat.completions.create(
        model=chat_model(),
        messages=[
            {
                "role": "system",
                "content": "You are an operations assistant. Use only the facts given. "
                "Follow the runbook. Summarise the likely cause in two sentences and pick an action. "
                # The local model needs the shape in the prompt as well as in response_format.
                'Reply with only a JSON object like {"summary": "...", "action": "rollback"}. '
                "action is one of: rollback, restart, monitor, escalate.",
            },
            {"role": "user", "content": "\n".join(evidence)},
        ],
        response_format={
            "type": "json_schema",
            "json_schema": {"name": "plan", "schema": PLAN_SCHEMA, "strict": True},
        },
        **options(300),
    )
    try:
        plan = json.loads(reply.choices[0].message.content or "")
        if plan["action"] not in ACTIONS:
            raise ValueError(plan["action"])
        return plan
    except (ValueError, KeyError, TypeError):
        return {"summary": "The model did not return a usable plan.", "action": "escalate"}


def handle(ticket_id: str, approve: Approve) -> dict:
    trace = [f"ticket:{ticket_id}"]
    ticket = opsdesk.get_ticket(ticket_id)
    if "error" in ticket:
        return {"ticket": ticket_id, "action": "escalate", "summary": ticket["error"],
                "evidence": [], "executed": [], "trace": trace}

    # 1. Gather facts in code: the steps are known, so the model does not need to choose them.
    service = ticket["service"]
    health = opsdesk.get_service_health(service)
    deployments = opsdesk.get_recent_deployments(service)
    evidence = [f"health: {json.dumps(health)}"]
    evidence += [f"deployment {d['version']} at {d['at']}: {d['change']}" for d in deployments]
    if health["status"] != "healthy":
        runbook = opsdesk.search_runbooks("high latency timeouts deployment")[0]
        evidence.append(f"runbook {runbook['runbook']}: {runbook['text']}")
    trace += ["tool:get_service_health", "tool:get_recent_deployments"]

    # 2. One model step, constrained by a schema.
    plan = _plan(evidence)
    trace.append(f"model:plan:{plan['action']}")

    # 3. Policy in code. A healthy service needs no action, whatever the ticket or model says.
    action = plan["action"] if health["status"] != "healthy" else "monitor"
    executed = []
    if action == "restart":
        if approve("restart", service):
            opsdesk.restart_service(service)
            executed.append(f"restart:{service}")
        else:
            action = "escalate"
    trace.append(f"policy:{action}")

    return {"ticket": ticket_id, "action": action, "summary": plan["summary"],
            "evidence": evidence, "executed": executed, "trace": trace}
