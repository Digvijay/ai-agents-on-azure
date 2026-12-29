using System.ClientModel;
using System.ClientModel.Primitives;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Azure.Identity;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;

namespace AgentLab;

/// <summary>One way to reach a model, whether it runs locally or in Microsoft Foundry.</summary>
public static class Lab
{
    public static string RepoRoot { get; } = FindRoot();

    private static readonly Lazy<Connection> Current = new(Connect);

    private sealed record Connection(OpenAIClient Client, string ChatModel, string EmbeddingModel, bool IsLocal);

    public static bool IsLocal => Current.Value.IsLocal;

    public static string ChatModel => Current.Value.ChatModel;

    public static OpenAIClient OpenAI() => Current.Value.Client;

    public static ChatClient Chat() => Current.Value.Client.GetChatClient(Current.Value.ChatModel);

    public static IChatClient ChatClient() => Chat().AsIChatClient();

    /// <summary>Generation settings that work on both providers.</summary>
    public static ChatOptions Options(int maxTokens = 500) => IsLocal
        ? new ChatOptions { Temperature = 0, MaxOutputTokens = maxTokens }
        // Reasoning models accept only the default temperature, and spend output tokens on thinking
        // before they answer. A small limit makes the request fail, so keep a generous floor.
        : new ChatOptions { MaxOutputTokens = Math.Max(maxTokens * 4, 2000) };

    public static IEmbeddingGenerator<string, Embedding<float>> Embeddings() =>
        Current.Value.Client.GetEmbeddingClient(Current.Value.EmbeddingModel).AsIEmbeddingGenerator();

    private static Connection Connect()
    {
        LoadDotEnv();
        var provider = Env("MODEL_PROVIDER", "local").ToLowerInvariant();
        var options = new OpenAIClientOptions { NetworkTimeout = TimeSpan.FromMinutes(10) };

        if (provider == "local")
        {
            var stateFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agentlab", "server.json");
            if (!File.Exists(stateFile))
            {
                throw new InvalidOperationException("The local model server is not running. Run: python -m agentlab.server start");
            }

            using var state = JsonDocument.Parse(File.ReadAllText(stateFile));
            var models = state.RootElement.GetProperty("models");
            options.Endpoint = new Uri(state.RootElement.GetProperty("url").GetString() + "/v1");
            return new Connection(
                new OpenAIClient(new ApiKeyCredential("local"), options),
                models.GetProperty(Env("LOCAL_CHAT_MODEL", "qwen2.5-1.5b")).GetString()!,
                models.GetProperty(Env("LOCAL_EMBED_MODEL", "qwen3-embedding-0.6b")).GetString()!,
                IsLocal: true);
        }

        if (provider != "foundry")
        {
            throw new InvalidOperationException("MODEL_PROVIDER must be 'local' or 'foundry'.");
        }

        options.Endpoint = new Uri(Require("FOUNDRY_BASE_URL"));
        var key = Env("FOUNDRY_API_KEY", "");
        var client = key.Length > 0
            ? new OpenAIClient(new ApiKeyCredential(key), options)
            : new OpenAIClient(new BearerTokenPolicy(new DefaultAzureCredential(), "https://ai.azure.com/.default"), options);
        return new Connection(client, Require("FOUNDRY_CHAT_MODEL"), Env("FOUNDRY_EMBED_MODEL", ""), IsLocal: false);
    }

    private static string Env(string name, string fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : fallback;

    public static string Require(string name)
    {
        LoadDotEnv();
        var value = Env(name, "");
        return value.Length > 0 && !value.Contains('<')
            ? value
            : throw new InvalidOperationException($"Set {name} in your .env file (see .env.example).");
    }

    private static void LoadDotEnv()
    {
        var path = Path.Combine(RepoRoot, ".env");
        if (!File.Exists(path))
        {
            return;
        }

        foreach (var line in File.ReadLines(path).Select(l => l.Trim()))
        {
            var split = line.IndexOf('=');
            if (split > 0 && !line.StartsWith('#'))
            {
                var name = line[..split].Trim();
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
                {
                    Environment.SetEnvironmentVariable(name, line[(split + 1)..].Trim().Trim('"', '\''));
                }
            }
        }
    }

    // This file lives at shared/dotnet/AgentLab/Lab.cs.
    private static string FindRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", ".."));
}
