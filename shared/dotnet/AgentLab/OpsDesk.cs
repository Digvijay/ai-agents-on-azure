using System.ComponentModel;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AgentLab;

/// <summary>The running scenario: the Contoso cloud operations desk (all data is fictional).</summary>
public static partial class OpsDesk
{
    private static JsonObject state = Load();

    public static JsonObject State => state;

    public static void Reset() => state = Load();

    [Description("Get status, p95 latency and error rate for one service, for example 'checkout'.")]
    public static string GetServiceHealth([Description("Service name")] string service) =>
        Services[Key(service)] is { } info ? info.ToJsonString() : Unknown(service);

    [Description("Get recent deployments of one service, newest first.")]
    public static string GetRecentDeployments([Description("Service name")] string service)
    {
        if (!Services.ContainsKey(Key(service)))
        {
            return Unknown(service);
        }

        var matches = state["deployments"]!.AsArray()
            .Where(d => (string?)d!["service"] == Key(service))
            .Select(d => d!.DeepClone());
        return new JsonArray([.. matches]).ToJsonString();
    }

    [Description("Get one incident ticket by id, for example 'INC-1042'.")]
    public static string GetTicket([Description("Ticket id")] string ticketId) =>
        state["tickets"]![ticketId.Trim().ToUpperInvariant()]?.ToJsonString() ?? $"No ticket '{ticketId}'.";

    public static IReadOnlyDictionary<string, string> Runbooks() =>
        Directory.GetFiles(Path.Combine(Lab.RepoRoot, "data", "runbooks"), "*.md")
            .Order()
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p), File.ReadAllText);

    [Description("Keyword search over operations runbooks. Returns the two best matches.")]
    public static string SearchRunbooks([Description("What to look for")] string query)
    {
        var words = Words(query);
        var best = Runbooks()
            .Select(r => (Score: Words(r.Value).Intersect(words).Count(), r.Key, r.Value))
            .Where(r => r.Score > 0)
            .OrderByDescending(r => r.Score)
            .Take(2)
            .Select(r => $"{r.Key}\n{r.Value}");
        return string.Join("\n\n", best);
    }

    [Description("Restart a service. This is disruptive and needs human approval.")]
    public static string RestartService([Description("Service name")] string service)
    {
        if (Services[Key(service)] is not JsonObject info)
        {
            return Unknown(service);
        }

        info["status"] = "healthy";
        info["p95_ms"] = 180;
        info["error_rate"] = 0.001;
        state["audit"]!.AsArray().Add(new JsonObject { ["action"] = "restart", ["service"] = Key(service) });
        return $"Restarted {Key(service)}.";
    }

    private static JsonObject Services => state["services"]!.AsObject();

    private static string Key(string service) => service.Trim().ToLowerInvariant();

    private static string Unknown(string service) =>
        $"Unknown service '{service}'. Known services: {string.Join(", ", Services.Select(s => s.Key))}";

    private static HashSet<string> Words(string text) =>
        [.. Word().Matches(text.ToLowerInvariant()).Select(m => m.Value)];

    private static JsonObject Load() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Lab.RepoRoot, "data", "opsdesk.json")))!.AsObject();

    [GeneratedRegex("[a-z0-9]+")]
    private static partial Regex Word();
}
