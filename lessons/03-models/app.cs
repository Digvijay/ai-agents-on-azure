#:project ../../shared/dotnet/AgentLab/AgentLab.csproj

// Lesson 03: usage, temperature, a stable wrong answer, streaming and the Responses API.
// Run from this folder: dotnet run app.cs

using System.ClientModel;
using System.Diagnostics;
using AgentLab;
using Microsoft.Extensions.AI;
using OpenAI.Chat;
using OpenAI.Responses;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

var client = Lab.ChatClient();
Console.WriteLine($"Model: {Lab.ChatModel}");

Console.WriteLine("\n--- History is resent every turn ---");
List<ChatMessage> history = [new(ChatRole.System, "You help engineers who run web services. Answer in one short sentence.")];
foreach (var question in (string[])["Our checkout API is slow. What should I check first?", "And after that?"])
{
    history.Add(new(ChatRole.User, question));
    var reply = await client.GetResponseAsync(history, Lab.Options(60));
    history.AddRange(reply.Messages);
    Console.WriteLine($"input {reply.Usage?.InputTokenCount}, output {reply.Usage?.OutputTokenCount}, finish {reply.FinishReason}");
}

Console.WriteLine("\n--- Temperature ---");
foreach (var temperature in (float[])[0f, 1.3f])
{
    var options = Lab.Options(12);
    options.Temperature = temperature;
    options.TopP = 1;
    if (Lab.IsLocal)
    {
        // The local model defaults to top_k = 1, which hides the effect of temperature.
        options.RawRepresentationFactory = _ => new ChatCompletionOptions { Metadata = { ["top_k"] = "50" } };
    }

    try
    {
        List<string> names = [];
        for (var i = 0; i < 3; i++)
        {
            var reply = await client.GetResponseAsync("Invent a short codename for a server. Reply with the name only.", options);
            names.Add(reply.Text.Trim());
        }

        Console.WriteLine($"{temperature}: {string.Join(" | ", names)}");
    }
    catch (ClientResultException error) when (error.Status == 400)
    {
        Console.WriteLine($"This model does not accept sampling settings: {error.Message}");
    }
}

Console.WriteLine("\n--- Temperature 0 is steady, not correct ---");
for (var i = 0; i < 3; i++)
{
    var reply = await client.GetResponseAsync("What is 4817 * 37? Reply with the number only.", Lab.Options(20));
    Console.WriteLine($"{reply.Text.Trim()} (correct answer: {4817 * 37})");
}

Console.WriteLine("\n--- Streaming and latency ---");
await Measure("short output", "What is p95 latency? One sentence.", 30);
await Measure("long output", "Explain p95 latency in detail with examples.", 150);

Console.WriteLine("\n--- Responses API with server-side state ---");
var responses = Lab.OpenAI().GetResponsesClient().AsIChatClient(Lab.ChatModel);
var stored = Lab.Options(60);
stored.RawRepresentationFactory = _ => new CreateResponseOptions { StoredOutputEnabled = true };
var first = await responses.GetResponseAsync("My name is Ana and I am on call. Greet me briefly.", stored);
Console.WriteLine(first.Text);
stored.ConversationId = first.ConversationId;
var second = await responses.GetResponseAsync("What is my name?", stored);
Console.WriteLine($"{second.Text} (input tokens: {second.Usage?.InputTokenCount})");

async Task Measure(string label, string prompt, int maxTokens)
{
    var clock = Stopwatch.StartNew();
    TimeSpan? firstToken = null;
    long? output = null;
    await foreach (var update in client.GetStreamingResponseAsync(prompt, Lab.Options(maxTokens)))
    {
        if (update.Text.Length > 0)
        {
            firstToken ??= clock.Elapsed;
        }

        output = update.Contents.OfType<UsageContent>().FirstOrDefault()?.Details.OutputTokenCount ?? output;
    }

    Console.WriteLine($"{label,-13} first token {firstToken?.TotalSeconds:F2}s, total {clock.Elapsed.TotalSeconds:F2}s, output tokens {output}");
}
