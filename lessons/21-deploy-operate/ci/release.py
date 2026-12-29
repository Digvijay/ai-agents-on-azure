"""Release steps for the hosted agent. Needs Azure: set FOUNDRY_PROJECT_ENDPOINT and sign in.

  python release.py pin-live   pin the endpoint to what it serves now, and print that version
  python release.py newest     print the newest version
  python release.py pin 4      route the endpoint to version 4 (promote, or roll back)
"""

from __future__ import annotations

import argparse
import os

from azure.ai.projects import AIProjectClient
from azure.ai.projects.models import AgentEndpointConfig, FixedRatioVersionSelectionRule, VersionSelector
from azure.identity import DefaultAzureCredential

AGENT = "opsdesk-agent"


def served(agent) -> str:
    """The version the endpoint serves now: the pinned one, otherwise the latest."""
    endpoint = agent.agent_endpoint
    selector = endpoint.version_selector if endpoint else None
    rules = selector.version_selection_rules if selector else None
    pinned = rules[0].agent_version if rules else ""
    return pinned if pinned.isdigit() else agent.versions.latest.version


def pin(project: AIProjectClient, version: str) -> None:
    rule = FixedRatioVersionSelectionRule(agent_version=version, traffic_percentage=100)
    project.agents.update_details(
        agent_name=AGENT,
        agent_endpoint=AgentEndpointConfig(version_selector=VersionSelector(version_selection_rules=[rule])),
    )


def run(project: AIProjectClient, command: str, version: str | None = None) -> str:
    if command == "pin":
        if not version or not version.isdigit():
            raise SystemExit("pin needs a version number, for example: release.py pin 4")
        pin(project, version)
        return version
    agent = project.agents.get(agent_name=AGENT)
    if command == "newest":
        return agent.versions.latest.version
    live = served(agent)
    pin(project, live)
    return live


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=["pin-live", "newest", "pin"])
    parser.add_argument("version", nargs="?")
    args = parser.parse_args()
    endpoint = os.environ.get("FOUNDRY_PROJECT_ENDPOINT")
    if not endpoint:
        raise SystemExit("Set FOUNDRY_PROJECT_ENDPOINT first.")
    with AIProjectClient(endpoint=endpoint, credential=DefaultAzureCredential()) as project:
        print(run(project, args.command, args.version))


if __name__ == "__main__":
    main()
