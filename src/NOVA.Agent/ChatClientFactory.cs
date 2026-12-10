using Microsoft.Extensions.AI;
using OpenAI;

// Sentry's .NET agent tracing is shipped as experimental API (SENTRY0001).
#pragma warning disable SENTRY0001
using OpenAI.Chat;
using System.ClientModel;

namespace Nova.Agent;

public static class ChatClientFactory
{
    /// <summary>
    /// Order matters. Sentry must wrap the provider BEFORE the function-invocation
    /// client is built, otherwise tool spans never attach to the agent span.
    /// </summary>
    public static IChatClient Create(Config cfg, Storage store)
    {
        var raw = cfg.Provider == "cloud" ? CreateCloud(cfg) : CreateOllama(cfg);

        var traced = raw.AddSentry(o =>
        {
            o.Experimental.AgentName = "NOVA";
            // NOVA privacy rule: metadata yes, content no (unless explicitly opted in).
            o.Experimental.RecordInputs = cfg.RecordContent;
            o.Experimental.RecordOutputs = cfg.RecordContent;
        });

        return new ChatClientBuilder(traced)
            .UseFunctionInvocation()
            .Build();
    }

    private static IChatClient CreateOllama(Config cfg)
    {
        // Local CPU inference regularly exceeds HttpClient's 100s default timeout.
        var http = new HttpClient
        {
            BaseAddress = new Uri(cfg.OllamaEndpoint!.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromMinutes(10),
        };
        return new OllamaSharp.OllamaApiClient(http, cfg.Model, null!);
    }

    private static IChatClient CreateCloud(Config cfg)
    {
        if (string.IsNullOrWhiteSpace(cfg.CloudApiKey))
            throw new InvalidOperationException("NOVA_CLOUD_API_KEY is not set");
        if (string.IsNullOrWhiteSpace(cfg.CloudBaseUrl))
            throw new InvalidOperationException("NOVA_CLOUD_BASE_URL is not set");

        var options = new OpenAIClientOptions { Endpoint = new Uri(cfg.CloudBaseUrl) };
        var client = new OpenAIClient(new ApiKeyCredential(cfg.CloudApiKey), options);

        return client.GetChatClient(cfg.Model).AsIChatClient();
    }
}
