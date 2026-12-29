"""Lesson 20: decide allow, deny or needs_approval for every tool call, and record the decision."""

from __future__ import annotations

import hashlib
import json
from collections.abc import Callable
from dataclasses import dataclass
from datetime import datetime, timezone
from pathlib import Path

from agent_framework import FunctionInvocationContext, FunctionMiddleware

POLICY = json.loads(Path(__file__).with_name("policy.json").read_text(encoding="utf-8"))
ALLOW, DENY, NEEDS_APPROVAL = "allow", "deny", "needs_approval"
AGENT_ID = "agent:opsdesk"


@dataclass(frozen=True)
class User:
    """The signed-in person. In a real app this comes from a validated token, never from the chat."""

    name: str
    role: str


def decide(user: User, tool: str) -> str:
    """Anything the policy does not list is denied."""
    return POLICY["roles"].get(user.role, {}).get(tool, DENY)


def _digest(entry: dict) -> str:
    return hashlib.sha256(json.dumps(entry, sort_keys=True, default=str).encode()).hexdigest()


class AuditLog:
    """Append-only list where each entry includes the hash of the one before it."""

    def __init__(self) -> None:
        self.entries: list[dict] = []

    def write(self, **fields) -> None:
        entry = {
            "time": datetime.now(timezone.utc).isoformat(timespec="seconds"),
            **fields,
            "previous": self.entries[-1]["hash"] if self.entries else "",
        }
        entry["hash"] = _digest(entry)
        self.entries.append(entry)

    def verify(self) -> bool:
        previous = ""
        for entry in self.entries:
            body = {key: value for key, value in entry.items() if key != "hash"}
            if body["previous"] != previous or _digest(body) != entry["hash"]:
                return False
            previous = entry["hash"]
        return True


class PolicyMiddleware(FunctionMiddleware):
    """Runs around every tool call the framework is about to make, whatever the model said."""

    def __init__(self, user: User, audit: AuditLog, approver: Callable[[User, str, dict], User | None] | None = None):
        self.user, self.audit, self.approver = user, audit, approver

    async def process(self, context: FunctionInvocationContext, call_next) -> None:
        tool = context.function.name
        raw = context.arguments
        arguments = raw.model_dump() if hasattr(raw, "model_dump") else dict(raw)
        decision = decide(self.user, tool)

        approved_by = None
        if decision == NEEDS_APPROVAL and self.approver:
            approver = self.approver(self.user, tool, arguments)
            # Four eyes: the approver must have the role and must not be the requester.
            if approver and approver.name != self.user.name and approver.role in POLICY["approver_roles"]:
                approved_by = approver.name

        execute = decision == ALLOW or approved_by is not None
        # Logged before the tool runs, so a crash half way still leaves a trace.
        self.audit.write(
            agent=AGENT_ID, on_behalf_of=self.user.name, role=self.user.role, tool=tool,
            arguments=arguments, decision=decision, approved_by=approved_by, executed=execute,
        )
        if not execute:
            reason = "no valid approval" if decision == NEEDS_APPROVAL else f"role '{self.user.role}' may not do this"
            context.result = f"Blocked by policy: {tool} was not run ({reason})."
            return
        await call_next()
