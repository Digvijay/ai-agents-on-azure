"""A tiny MCP server that reports the trace context it received (lesson 18)."""

from mcp.server import MCPServer
from mcp.server.mcpserver import Context

server = MCPServer("trace-echo", log_level="WARNING")


@server.tool()
def whoami(ctx: Context) -> str:
    """Return who is calling."""
    meta = ctx.request_context.meta or {}
    return f"traceparent={meta.get('traceparent')}"


if __name__ == "__main__":
    server.run("stdio")
