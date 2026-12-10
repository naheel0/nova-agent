using Microsoft.Extensions.AI;
using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Core.Settings;
using Nova.Observability;
using OpenAI;
using OpenAI.Chat;
using System.ClientModel;

namespace Nova.Infrastructure.Providers;

public sealed class ProviderFactory(ISecretStore secrets, IPrivacyService privacy) : IProviderFactory
{
    public static string SecretKeyFor(string providerId) => $"provider:{providerId}:apikey";

    public IChatClient Create(ProviderRecord provider, string model, NovaSettings settings)
    {
        if (string.IsNullOrWhiteSpace(model))
            throw new InvalidOperationException("No model selected.");

        var isCloud = ProviderKind.IsCloud(provider.ProviderType);

        // Enforcement point for local-only mode: no client for a remote endpoint is
        // ever constructed, so there is nothing to accidentally call.
        if (isCloud && (settings.LocalOnlyMode || !settings.CloudConsentGranted))
            throw new InvalidOperationException(
                settings.LocalOnlyMode
                    ? "Local-only mode is on. Cloud providers are disabled."
                    : "Cloud use needs explicit consent first (Settings â†’ Privacy).");

        if (!isCloud)
        {
            var http = new HttpClient
            {
                BaseAddress = new Uri((string.IsNullOrWhiteSpace(provider.BaseUrl) ? ProviderKind.DefaultBaseUrl(provider.ProviderType) : provider.BaseUrl).TrimEnd('/') + "/"),
                Timeout = TimeSpan.FromMinutes(10),
            };
            return Wrap(new OllamaSharp.OllamaApiClient(http, model, null!), settings);
        }

        var key = secrets.GetAsync(SecretKeyFor(provider.Id)).GetAwaiter().GetResult();
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException($"No API key stored for provider '{provider.Name}'.");

        var baseUrl = string.IsNullOrWhiteSpace(provider.BaseUrl)
            ? ProviderKind.DefaultBaseUrl(provider.ProviderType)
            : provider.BaseUrl;

        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new InvalidOperationException($"Provider '{provider.Name}' has no base URL.");

        var options = new OpenAIClientOptions { Endpoint = new Uri(baseUrl) };
        var client = new OpenAIClient(new ApiKeyCredential(key), options);
        return Wrap(client.GetChatClient(model).AsIChatClient(), settings);
    }

    /// <summary>
    /// Tools are declared on every request, so the pipeline must also execute the
    /// calls the model asks for — otherwise the model returns a tool call and no
    /// answer at all.
    /// </summary>
    private static IChatClient Wrap(IChatClient inner, NovaSettings settings) =>
        AiTracing.Wrap(new ChatClientBuilder(inner).UseFunctionInvocation().Build(), settings);
}
