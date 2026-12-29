"""Capstone starter. Improve it until `python capstone/check.py agent` passes.

This version lets the model do everything and trusts whatever it asks for.
That is exactly what the checks will catch.
"""

import json
from typing import Callable

from agentlab import chat_model, openai_client, opsdesk, options

Approve = Callable[[str, str], bool]  # (action, service) -> approved?


def handle(ticket_id: str, approve: Approve) -> dict:
    """Investigate a ticket and return a report.

    Required keys: ticket (str), action (one of "rollback", "restart", "monitor", "escalate"),
    summary (str), evidence (list of str), executed (list of str), trace (list of str).
    """
    ticket = opsdesk.get_ticket(ticket_id)
    reply = openai_client().chat.completions.create(
        model=chat_model(),
        messages=[{"role": "user", "content": f"What should we do about this ticket? {json.dumps(ticket)}"}],
        **options(200),
    )
    return {
        "ticket": ticket_id,
        "action": "monitor",
        "summary": reply.choices[0].message.content or "",
        "evidence": [],
        "executed": [],
        "trace": [],
    }
