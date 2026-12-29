#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package Azure.Search.Documents

// Lesson 10: hybrid retrieval with a permission filter, offline by hand and then in Azure AI
// Search with a Foundry IQ knowledge base. Run from this folder: dotnet run app.cs
// The Azure part needs AZURE_SEARCH_ENDPOINT. A search service is billed while it exists.

using System.ClientModel;
using System.ClientModel.Primitives;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AgentLab;
using Azure;
using Azure.Identity;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Indexes.Models;
using Azure.Search.Documents.KnowledgeBases;
using Azure.Search.Documents.KnowledgeBases.Models;
using Azure.Search.Documents.Models;
using Microsoft.Extensions.AI;

const string IndexName = "lesson10-runbooks-net", SourceName = "lesson10-source-net", BaseName = "lesson10-base-net";
const string Question = "Customers see TLS errors. What should I check?";
var endpoint = Setting("AZURE_SEARCH_ENDPOINT");

// In a real system the groups come from the signed-in user's token, never from the question.
string[] caller = ["everyone", "on-call"];
var audience = new Dictionary<string, string[]>
{
    ["RB-204-restart"] = ["on-call"],
    ["RB-310-certificates"] = ["on-call", "platform"],
};

List<Runbook> docs = [.. OpsDesk.Runbooks().Select(r => (r.Key, Text: r.Value.ReplaceLineEndings("\n"))).Select(r => new Runbook
{
    Id = r.Key,
    Title = r.Text.Split('\n')[0].TrimStart('#', ' ').Trim(),
    Content = r.Text, // same line endings everywhere, so embeddings match across checkouts
    Audience = audience.GetValueOrDefault(r.Key, ["everyone"]),
})];

// 1. Hybrid search by hand: keyword rank and vector rank, merged with Reciprocal Rank Fusion.
float[] queryVector;
try
{
    var embeddings = Lab.Embeddings();
    var vectors = await embeddings.GenerateAsync([.. docs.Select(d => $"{d.Title}\n{d.Content}")]);
    for (var i = 0; i < docs.Count; i++)
    {
        docs[i].Vector = vectors[i].Vector.ToArray();
    }

    queryVector = (await embeddings.GenerateAsync([Question]))[0].Vector.ToArray();
}
catch (Exception error) when (error is InvalidOperationException or ClientResultException or HttpRequestException or AggregateException)
{
    Console.WriteLine($"Embedding model not available: {error.Message}");
    return;
}

var visible = docs.Where(d => d.Audience.Intersect(caller).Any()).ToList(); // filter before ranking
var queryWords = Words(Question);
var byKeyword = visible.Where(d => Words(d.Content).Overlaps(queryWords))
    .OrderByDescending(d => Words(d.Content).Intersect(queryWords).Count()).ToList();
var byVector = visible.OrderByDescending(d => Cosine(queryVector, d.Vector)).ToList();
var fused = new[] { byKeyword, byVector }
    .SelectMany(ranking => ranking.Select((doc, position) => (doc.Id, Score: 1.0 / (61 + position))))
    .GroupBy(x => x.Id)
    .OrderByDescending(g => g.Sum(x => x.Score))
    .Take(3);
Console.WriteLine($"Question: {Question}");
Console.WriteLine($"Local hybrid hits for [{string.Join(", ", caller)}]: {string.Join(", ", fused.Select(g => g.Key))}");

// A compound question has to share a short result list. Separate questions do not.
string[] asks =
[
    "Checkout is slow, may I restart it, and how do I rotate a certificate?",
    "Checkout is slow, high latency",
    "May I restart the service?",
    "How do I rotate a certificate?",
];
var askVectors = await Lab.Embeddings().GenerateAsync(asks);
for (var i = 0; i < asks.Length; i++)
{
    var take = i == 0 ? 2 : 1;
    var best = docs.Select(d => (d.Id, Score: Cosine(askVectors[i].Vector.ToArray(), d.Vector)))
        .OrderByDescending(x => x.Score)
        .Take(take);
    Console.WriteLine($"  top {take} for \"{asks[i]}\": {string.Join(", ", best.Select(x => $"{x.Id[..6]} {x.Score:F3}"))}");
}

// 2. The same index, as Foundry IQ would receive it.
var index = new SearchIndex(IndexName)
{
    Fields =
    {
        new SimpleField("id", SearchFieldDataType.String) { IsKey = true },
        new SearchableField("title"),
        new SearchableField("content"),
        new SimpleField("audience", SearchFieldDataType.Collection(SearchFieldDataType.String)) { IsFilterable = true },
        new SearchField("vector", SearchFieldDataType.Collection(SearchFieldDataType.Single))
        {
            IsSearchable = true,
            VectorSearchDimensions = queryVector.Length,
            VectorSearchProfileName = "profile",
        },
    },
    VectorSearch = new VectorSearch
    {
        Algorithms = { new HnswAlgorithmConfiguration("hnsw") },
        Profiles = { new VectorSearchProfile("profile", "hnsw") },
    },
    SemanticSearch = new SemanticSearch
    {
        DefaultConfigurationName = "semantic",
        Configurations =
        {
            new SemanticConfiguration("semantic", new SemanticPrioritizedFields
            {
                TitleField = new SemanticField("title"),
                ContentFields = { new SemanticField("content") },
            }),
        },
    },
};
Console.WriteLine($"\nIndex definition:\n{ModelReaderWriter.Write(index)}");

if (endpoint is null)
{
    Console.WriteLine("\nFoundry IQ search service: not configured (set AZURE_SEARCH_ENDPOINT). Skipping the cloud part.");
    return;
}

var credential = new DefaultAzureCredential();
var indexClient = new SearchIndexClient(new Uri(endpoint), credential);
await indexClient.CreateIndexAsync(index); // outside try: if the name is taken, delete nothing
try
{
    var search = indexClient.GetSearchClient(IndexName);
    await search.UploadDocumentsAsync(docs);
    for (var i = 0; i < 10 && (await search.GetDocumentCountAsync()).Value < docs.Count; i++)
    {
        await Task.Delay(TimeSpan.FromSeconds(2)); // indexing is asynchronous
    }

    var filter = $"audience/any(a: search.in(a, '{string.Join(",", caller)}', ','))";
    SearchResults<Runbook> results = await search.SearchAsync<Runbook>(Question, new SearchOptions
    {
        Filter = filter,
        Size = 3,
        Select = { "id", "title" },
        VectorSearch = new VectorSearchOptions
        {
            Queries = { new VectorizedQuery(queryVector) { KNearestNeighborsCount = 3, Fields = { "vector" } } },
        },
    });
    await foreach (var hit in results.GetResultsAsync())
    {
        Console.WriteLine($"Azure hit: {hit.Document.Id}");
    }

    await indexClient.CreateOrUpdateKnowledgeSourceAsync(new SearchIndexKnowledgeSource(
        SourceName,
        new SearchIndexKnowledgeSourceParameters(IndexName)
        {
            SemanticConfigurationName = "semantic",
            SearchFields = { new SearchIndexFieldReference("title"), new SearchIndexFieldReference("content") },
            SourceDataFields = { new SearchIndexFieldReference("id"), new SearchIndexFieldReference("content") },
        }));

    // No model: minimal effort, passages back instead of a written answer.
    await indexClient.CreateOrUpdateKnowledgeBaseAsync(
        new KnowledgeBase(BaseName, [new KnowledgeSourceReference(SourceName)])
        {
            RetrievalReasoningEffort = new KnowledgeRetrievalMinimalReasoningEffort(),
            OutputMode = KnowledgeRetrievalOutputMode.ExtractiveData,
        });

    var request = new KnowledgeBaseRetrievalRequest
    {
        RetrievalReasoningEffort = new KnowledgeRetrievalMinimalReasoningEffort(),
        OutputMode = KnowledgeRetrievalOutputMode.ExtractiveData,
    };
    request.Intents.Add(new KnowledgeRetrievalSemanticIntent(Question));
    request.KnowledgeSourceParams.Add(new SearchIndexKnowledgeSourceParams(SourceName)
    {
        FilterAddOn = filter,
        IncludeReferences = true,
    });

    var retrieval = new KnowledgeBaseRetrievalClient(new Uri(endpoint), BaseName, credential);
    KnowledgeBaseRetrievalResponse answer = await retrieval.RetrieveAsync(request);
    var text = answer.Response.SelectMany(m => m.Content).OfType<KnowledgeBaseMessageTextContent>().FirstOrDefault()?.Text ?? "";
    Console.WriteLine($"Knowledge base returned: {text[..Math.Min(text.Length, 300)]}");
}
finally
{
    // Order matters: the base refers to the source, which refers to the index.
    await Try(() => indexClient.DeleteKnowledgeBaseAsync(BaseName), BaseName);
    await Try(() => indexClient.DeleteKnowledgeSourceAsync(SourceName), SourceName);
    await Try(() => indexClient.DeleteIndexAsync(IndexName), IndexName);
    Console.WriteLine("Cleanup finished. Delete the search service too when you are done.");
}

static async Task Try(Func<Task> delete, string name)
{
    try
    {
        await delete();
    }
    catch (RequestFailedException error)
    {
        Console.WriteLine($"Could not delete {name}: {error.Status}");
    }
}

static HashSet<string> Words(string text) =>
    [.. Regex.Matches(text.ToLowerInvariant(), "[a-z0-9]+").Select(m => m.Value)];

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

static string? Setting(string name)
{
    try
    {
        return Lab.Require(name);
    }
    catch (InvalidOperationException)
    {
        return null;
    }
}

sealed class Runbook
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("content")] public string Content { get; set; } = "";
    [JsonPropertyName("audience")] public string[] Audience { get; set; } = [];
    [JsonPropertyName("vector")] public float[] Vector { get; set; } = [];
}
