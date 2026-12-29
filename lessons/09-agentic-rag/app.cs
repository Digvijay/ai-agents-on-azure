#:project ../../shared/dotnet/AgentLab/AgentLab.csproj

// Lesson 09: chunking, hybrid search, citations, an agentic retrieval loop and retrieval evaluation.
// Run from this folder: dotnet run app.cs

using System.Text.RegularExpressions;
using AgentLab;
using Microsoft.Extensions.AI;

var client = Lab.ChatClient();
var embedder = Lab.Embeddings();

// One chunk per runbook step, prefixed with the runbook id and title.
var chunks = new Dictionary<string, string>();
foreach (var (name, text) in OpsDesk.Runbooks())
{
    var runbook = string.Join('-', name.Split('-').Take(2));
    var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var heading = lines[0].Split(": ", 2)[^1];
    for (var i = 1; i < lines.Length; i++)
    {
        chunks[$"{runbook}#{i - 1}"] = $"{runbook} {heading}. {lines[i].TrimStart("-0123456789. ".ToCharArray())}";
    }
}

var ids = chunks.Keys.ToList();
var embeddings = await embedder.GenerateAsync(ids.Select(id => chunks[id]));
var vectors = ids.Zip(embeddings).ToDictionary(p => p.First, p => p.Second.Vector.ToArray());
var queryCache = new Dictionary<string, float[]>(); // embedding costs time or money
var tokens = ids.ToDictionary(id => id, id => Words(chunks[id]));
var averageLength = tokens.Values.Average(t => t.Length);
Console.WriteLine($"{ids.Count} chunks, {vectors[ids[0]].Length} dimensions");

async Task<List<string>> VectorSearch(string query, int k = 3)
{
    if (!queryCache.TryGetValue(query, out var q))
    {
        queryCache[query] = q = (await embedder.GenerateVectorAsync(query)).ToArray();
    }

    return ids.OrderByDescending(id => Cosine(q, vectors[id])).Take(k).ToList();
}

// BM25, the classic keyword ranking formula.
Task<List<string>> KeywordSearch(string query, int k = 3)
{
    var scores = ids.ToDictionary(id => id, _ => 0.0);
    foreach (var term in Words(query).Distinct())
    {
        var matching = ids.Where(id => tokens[id].Contains(term)).ToList();
        var rarity = Math.Log(1 + (ids.Count - matching.Count + 0.5) / (matching.Count + 0.5));
        foreach (var id in matching)
        {
            double count = tokens[id].Count(t => t == term);
            scores[id] += rarity * count * 2.2 / (count + 1.2 * (0.25 + 0.75 * tokens[id].Length / averageLength));
        }
    }

    return Task.FromResult(ids.Where(id => scores[id] > 0).OrderByDescending(id => scores[id]).Take(k).ToList());
}

// Hybrid search: merge the two rankings with reciprocal rank fusion.
async Task<List<string>> HybridSearch(string query, int k = 3)
{
    var fused = new Dictionary<string, double>();
    foreach (var results in new[] { await KeywordSearch(query, 10), await VectorSearch(query, 10) })
    {
        for (var rank = 0; rank < results.Count; rank++)
        {
            fused[results[rank]] = fused.GetValueOrDefault(results[rank]) + 1.0 / (61 + rank);
        }
    }

    return fused.OrderByDescending(p => p.Value).Take(k).Select(p => p.Key).ToList();
}

async Task<string> Ask(string system, string user, int maxTokens)
{
    var response = await client.GetResponseAsync(
        [new(ChatRole.System, system), new(ChatRole.User, user)], Lab.Options(maxTokens));
    return response.Text.Trim();
}

async Task<string> Answer(string question, List<string> sourceIds)
{
    var sources = string.Join("\n", sourceIds.Select(id => $"[{id}] {chunks[id]}"));
    var reply = await Ask(
        "Answer in one or two sentences using only the sources. Put the source id in square brackets after each fact.",
        $"Sources:\n{sources}\n\nQuestion: {question}", 150);

    // Code checks the citations. A real id still does not prove the source supports the claim.
    var cited = Regex.Matches(reply, @"RB-\d+#\d+").Select(m => m.Value).Distinct().ToList();
    var check = cited.Count == 0 ? "WARNING: no citations, treat as ungrounded"
        : cited.Except(sourceIds).Any() ? "WARNING: cites a source we never sent"
        : $"citations ok: {string.Join(", ", cited)}";
    return $"{reply}\n  ({check})";
}

// The model judges and reformulates. Code limits the attempts and owns the "I do not know" path.
async Task<string> AgenticRag(string question, int maxSearches = 3)
{
    var query = question;
    List<string> tried = [];
    for (var attempt = 1; attempt <= maxSearches; attempt++)
    {
        tried.Add(query);
        var hits = await HybridSearch(query);
        List<string> useful = [];
        foreach (var id in hits)
        {
            var verdict = await Ask("You are a strict grader. Answer with one word: yes or no.",
                $"Passage: {chunks[id]}\nQuestion: {question}\nDoes the passage help to answer the question?", 5);
            if (verdict.StartsWith("yes", StringComparison.OrdinalIgnoreCase))
            {
                useful.Add(id);
            }
        }

        Console.WriteLine($"  search {attempt}: '{query}' found {string.Join(",", hits)}; useful: {string.Join(",", useful)}");
        if (useful.Count > 0)
        {
            return await Answer(question, useful);
        }

        query = (await Ask(
            "Rewrite the question as a short search query. Our runbooks use terms like latency, timeouts, restart, " +
            "approval, certificate, TLS, notification emails. Reply with the query only.",
            $"Question: {question}\nAlready tried: {string.Join("; ", tried)}", 40)).Trim('"');
        if (tried.Contains(query))
        {
            break;
        }
    }

    return "I could not find this in the runbooks. Please ask the service owner.";
}

Console.WriteLine("\n--- Classic RAG: retrieval decides what the model can say ---");
const string restartQuestion = "Checkout is slow, should I restart it?";
foreach (var (label, found) in new[]
{
    ("vector only", await VectorSearch(restartQuestion)),
    ("hybrid", await HybridSearch(restartQuestion)),
})
{
    Console.WriteLine($"{label}: sources {string.Join(",", found)}");
    Console.WriteLine(await Answer(restartQuestion, found));
}

Console.WriteLine("\n--- Agentic RAG ---");
foreach (var question in new[] { "Clients report TLS errors. What should we check?", "How do I reset a customer's password?" })
{
    Console.WriteLine(question);
    Console.WriteLine(await AgenticRag(question));
}

Console.WriteLine("\n--- Retrieval evaluation ---");
(string Question, string Runbook)[] golden =
[
    ("Checkout is slow, what should I check first?", "RB-101"),
    ("Our pages take seconds to respond", "RB-101"),
    ("Who has to approve a restart?", "RB-204"),
    ("Can I bounce the identity service at noon?", "RB-204"),
    ("Clients get TLS errors", "RB-310"),
    ("Partners say our signature is no longer valid", "RB-310"),
    ("Order confirmations arrive hours late", "RB-415"),
    ("The mail queue keeps growing", "RB-415"),
    ("RB-415", "RB-415"),
];

(string Name, Func<string, int, Task<List<string>>> Search)[] methods =
    [("keyword", KeywordSearch), ("vector", VectorSearch), ("hybrid", HybridSearch)];
foreach (var (name, search) in methods)
{
    List<double> ranks = [];
    foreach (var (question, expected) in golden)
    {
        var found = (await search(question, 3)).Select(id => id.Split('#')[0]).ToList();
        ranks.Add(found.Contains(expected) ? 1.0 / (found.IndexOf(expected) + 1) : 0);
    }

    Console.WriteLine($"{name,-8} hit@1 {ranks.Count(r => r == 1)}/{ranks.Count}  MRR {ranks.Average():F2}");
}

static string[] Words(string text) => [.. Regex.Matches(text.ToLowerInvariant(), "[a-z0-9]+").Select(m => m.Value)];

static double Cosine(float[] a, float[] b)
{
    double dot = 0, na = 0, nb = 0;
    for (var i = 0; i < a.Length; i++)
    {
        dot += a[i] * b[i];
        na += a[i] * a[i];
        nb += b[i] * b[i];
    }

    return dot / (Math.Sqrt(na) * Math.Sqrt(nb));
}
