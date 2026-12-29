#:sdk Microsoft.NET.Sdk.Web
#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package ModelContextProtocol

// Lesson 14: the operations desk as an MCP server over stdio. app.cs starts this process.
// The Web SDK is used only because it brings the .NET generic host with it.

using AgentLab;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders(); // stdout carries the protocol, so nothing else may write to it

builder.Services.AddMcpServer(o => o.ServerInfo = new() { Name = "opsdesk", Version = "1.0" })
    .WithStdioServerTransport()
    .WithTools([
        McpServerTool.Create(OpsDesk.GetServiceHealth, new() { Name = "get_service_health", ReadOnly = true }),
        McpServerTool.Create(OpsDesk.GetRecentDeployments, new() { Name = "get_recent_deployments", ReadOnly = true }),
        McpServerTool.Create(OpsDesk.GetTicket, new() { Name = "get_ticket", ReadOnly = true }),
        McpServerTool.Create(OpsDesk.RestartService, new() { Name = "restart_service", Destructive = true }),
    ])
    .WithResources([
        McpServerResource.Create(
            // A lookup, not a file path built from client input.
            (string name) => OpsDesk.Runbooks().TryGetValue(name, out var text)
                ? text
                : throw new McpProtocolException($"No runbook '{name}'.", McpErrorCode.InvalidParams),
            new() { UriTemplate = "opsdesk://runbooks/{name}", Name = "runbook", MimeType = "text/markdown" }),
    ])
    .WithPrompts([
        McpServerPrompt.Create(
            (string service) => $"Check the health and recent deployments of {service}. Say what changed and what to do next.",
            new() { Name = "triage" }),
    ]);

await builder.Build().RunAsync();
