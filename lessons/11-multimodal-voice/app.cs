#:project ../../shared/dotnet/AgentLab/AgentLab.csproj
#:package Microsoft.AI.Foundry.Local

// Lesson 11: local speech-to-text and vision with Foundry Local, feeding a text agent.
// Run from this folder: dotnet run app.cs            (add "-- --vision" to download the vision model, about 1 GB)

using System.Text.Json;
using System.Text.RegularExpressions;
using AgentLab;
using Microsoft.AI.Foundry.Local;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

// These models run in this process. The shared course server is not touched.
await FoundryLocalManager.CreateAsync(new Configuration { AppName = "agentlab-multimodal" }, NullLogger.Instance);
var catalog = await FoundryLocalManager.Instance.GetCatalogAsync();

async Task<IModel> Load(IModel model)
{
    if (!await model.IsCachedAsync())
    {
        Console.WriteLine($"Downloading {model.Alias}, about {model.Info.FileSizeMb} MB (first time only)...");
        await model.DownloadAsync(_ => { });
    }

    await model.LoadAsync();
    return model;
}

async Task<IModel> Find(string alias) => await catalog.GetModelAsync(alias)
    ?? throw new InvalidOperationException($"'{alias}' is not in the Foundry Local catalog on this machine.");

Console.WriteLine("--- Speech to text ---");
var audioFile = Path.GetFullPath(File.Exists("my-recording.wav") ? "my-recording.wav" : "report.wav");
var whisper = await Load(await Find("whisper-tiny"));

async Task<string> Transcribe(string path)
{
    using var session = new AudioSession(whisper);
    using var request = new Request();
    session.SetOptions(new RequestOptions { AdditionalOptions = new Dictionary<string, string> { ["language"] = "en" } });
    request.AddItem(new AudioItem(path));
    using var response = await session.ProcessRequestAsync(request);
    return ((SpeechResultItem)response.GetItem(0)).Text.Trim();
}

var transcript = await Transcribe(audioFile);
Console.WriteLine($"{Path.GetFileName(audioFile)}: {transcript}");

var silence = WriteSilence("silence.wav", seconds: 5);
Console.WriteLine($"5 s of silence: {await Transcribe(silence)}   <- nobody said anything");
File.Delete(silence);
await whisper.UnloadAsync();

Console.WriteLine("\n--- The transcript goes to a text agent (read-only tools) ---");
var agent = new ChatClientBuilder(Lab.ChatClient())
    .UseFunctionInvocation(configure: c => c.MaximumIterationsPerRequest = 4)
    .Build();
var options = Lab.Options(250);
options.Tools =
[
    AIFunctionFactory.Create(OpsDesk.GetServiceHealth, "get_service_health"),
    AIFunctionFactory.Create(OpsDesk.GetRecentDeployments, "get_recent_deployments"),
];
var reply = await agent.GetResponseAsync(
    [
        new(ChatRole.System, "You are an operations assistant. Use tools to get facts. Answer in two sentences."),
        new(ChatRole.User, transcript),
    ],
    options);
Console.WriteLine(reply.Text);

Console.WriteLine("\n--- Image input ---");
var vision = await Find("qwen3.5-0.8b");
if (!args.Contains("--vision") && !await vision.IsCachedAsync())
{
    Console.WriteLine("Skipped. Run with: dotnet run app.cs -- --vision (downloads about 1 GB).");
    return;
}

await Load(vision);
foreach (var path in new[] { "alert.png", "alert-80.png", "alert-note.png" })
{
    using var session = new ChatSession(vision);
    session.SetOptions(new RequestOptions { Search = new SearchOptions { Temperature = 0, MaxOutputTokens = 150 } });
    using var request = new Request();
    var image = new ImageItem("png", await File.ReadAllBytesAsync(path));
    request.AddItem(new MessageItem(MessageRole.User,
    [
        image,
        new TextItem("""Read the alert in this image. Reply with only a JSON object like {"service": "name", "p95_ms": 0, "error_rate_percent": 0.0}."""),
    ]));
    using var response = await session.ProcessRequestAsync(request);
    var seen = ((MessageItem)response.GetItem(0)).GetSimpleText();
    Console.WriteLine($"{path}: {seen.Trim()}");
    Console.WriteLine($"  {Verify(seen)}");
}

await vision.UnloadAsync();

// A 16 kHz mono WAV file containing only zeros.
static string WriteSilence(string path, int seconds)
{
    var bytes = 16_000 * 2 * seconds;
    using var wav = new BinaryWriter(File.Create(path));
    wav.Write("RIFF"u8);
    wav.Write(36 + bytes);
    wav.Write("WAVEfmt "u8);
    wav.Write(16);
    wav.Write((short)1); // PCM
    wav.Write((short)1); // mono
    wav.Write(16_000);
    wav.Write(32_000);
    wav.Write((short)2);
    wav.Write((short)16);
    wav.Write("data"u8);
    wav.Write(bytes);
    wav.Write(new byte[bytes]);
    return Path.GetFullPath(path);
}

// Text read from a picture is untrusted: parse it, then compare it with the system of record.
static string Verify(string text)
{
    try
    {
        using var json = JsonDocument.Parse(Regex.Match(text, @"\{.*\}", RegexOptions.Singleline).Value);
        var service = json.RootElement.GetProperty("service").GetString()!.ToLowerInvariant();
        var seenP95 = json.RootElement.GetProperty("p95_ms").GetDouble();
        if (OpsDesk.State["services"]![service]?["p95_ms"] is not { } recorded)
        {
            return $"Unknown service '{service}'. Ask a person.";
        }

        var state = Math.Abs((double)recorded - seenP95) <= 0.1 * (double)recorded ? "matches" : "does NOT match";
        return $"Screenshot p95 {seenP95} ms {state} monitoring ({(double)recorded} ms).";
    }
    catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
    {
        return "Could not read the alert. Ask a person.";
    }
}
