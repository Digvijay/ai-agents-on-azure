"""Operations desk MCP server (lesson 14).

python server.py                 stdio transport (the client starts this process)
python server.py --http 8120     streamable HTTP on http://127.0.0.1:8120/mcp
"""

import argparse

from mcp.server import MCPServer
from mcp.server.mcpserver.exceptions import ResourceNotFoundError
from mcp.types import ToolAnnotations

from agentlab import opsdesk

server = MCPServer("opsdesk", instructions="Operations desk data (fictional).", log_level="WARNING")

READ_ONLY = ToolAnnotations(read_only_hint=True, open_world_hint=False)
server.tool(annotations=READ_ONLY)(opsdesk.get_service_health)
server.tool(annotations=READ_ONLY)(opsdesk.get_recent_deployments)
server.tool(annotations=READ_ONLY)(opsdesk.get_ticket)


@server.tool(annotations=ToolAnnotations(destructive_hint=True))
def restart_service(service: str) -> dict:
    """Restart a service. This is disruptive and needs human approval."""
    return opsdesk.restart_service(service)


@server.resource("opsdesk://runbooks", mime_type="text/plain")
def runbook_index() -> str:
    """Names of all runbooks."""
    return "\n".join(opsdesk.runbooks())


@server.resource("opsdesk://runbooks/{name}", mime_type="text/markdown")
def runbook(name: str) -> str:
    """One runbook by name."""
    # A lookup, not a file path built from client input.
    text = opsdesk.runbooks().get(name)
    if text is None:
        raise ResourceNotFoundError(f"No runbook '{name}'.")
    return text


@server.prompt()
def triage(service: str) -> str:
    """A starting prompt for triaging one service."""
    return f"Check the health and recent deployments of {service}. Say what changed and what to do next."


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--http", type=int, help="serve streamable HTTP on this port")
    args = parser.parse_args()
    if args.http:
        server.run("streamable-http", port=args.http)
    else:
        server.run("stdio")
