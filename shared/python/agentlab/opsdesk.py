"""The running scenario: the Contoso cloud operations desk (all data is fictional).

Plain Python functions, so each lesson can wrap them with whatever it is teaching.
Changes are kept in memory only. Call reset() to start again.
"""

from __future__ import annotations

import copy
import json
import re

from .config import REPO_ROOT

_DATA = json.loads((REPO_ROOT / "data" / "opsdesk.json").read_text(encoding="utf-8"))
state: dict = copy.deepcopy(_DATA)


def reset() -> None:
    state.clear()
    state.update(copy.deepcopy(_DATA))


def _unknown(service: str) -> dict:
    return {"error": f"Unknown service '{service}'.", "known_services": sorted(state["services"])}


def list_services() -> list[str]:
    """List the names of all services run by the operations desk."""
    return sorted(state["services"])


def get_service_health(service: str) -> dict:
    """Get status, p95 latency and error rate for one service, for example 'checkout'."""
    info = state["services"].get(service.strip().lower())
    return {"service": service, **info} if info else _unknown(service)


def get_recent_deployments(service: str) -> list[dict] | dict:
    """Get recent deployments of one service, newest first."""
    name = service.strip().lower()
    if name not in state["services"]:
        return _unknown(service)
    return [d for d in state["deployments"] if d["service"] == name]


def get_ticket(ticket_id: str) -> dict:
    """Get one incident ticket by id, for example 'INC-1042'."""
    ticket = state["tickets"].get(ticket_id.strip().upper())
    return ticket or {"error": f"No ticket '{ticket_id}'."}


def runbooks() -> dict[str, str]:
    """All runbooks, keyed by file name."""
    folder = REPO_ROOT / "data" / "runbooks"
    return {p.stem: p.read_text(encoding="utf-8") for p in sorted(folder.glob("*.md"))}


def search_runbooks(query: str) -> list[dict]:
    """Keyword search over operations runbooks. Returns the two best matches."""
    words = set(re.findall(r"[a-z0-9]+", query.lower()))
    scored = [
        (len(words & set(re.findall(r"[a-z0-9]+", text.lower()))), name, text)
        for name, text in runbooks().items()
    ]
    scored.sort(key=lambda item: (-item[0], item[1]))
    return [{"runbook": name, "text": text} for score, name, text in scored[:2] if score]


def create_ticket(service: str, title: str, severity: str = "sev3") -> dict:
    """Open a new incident ticket. Severity is sev1, sev2 or sev3."""
    name = service.strip().lower()
    if name not in state["services"]:
        return _unknown(service)
    if severity not in ("sev1", "sev2", "sev3"):
        return {"error": "Severity must be sev1, sev2 or sev3."}
    ticket_id = f"INC-{1000 + len(state['tickets']) + 41}"
    ticket = {"id": ticket_id, "service": name, "title": title, "severity": severity, "status": "open"}
    state["tickets"][ticket_id] = ticket
    return ticket


def restart_service(service: str) -> dict:
    """Restart a service. This is disruptive and needs human approval."""
    name = service.strip().lower()
    if name not in state["services"]:
        return _unknown(service)
    state["services"][name].update(status="healthy", p95_ms=180, error_rate=0.001)
    state["audit"].append({"action": "restart", "service": name})
    return {"restarted": name}
