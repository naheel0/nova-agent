namespace Nova.Agent;

/// <summary>
/// All runtime configuration comes from environment variables so secrets never
/// live in the repo. See docs/privacy.md for the consent model.
/// </summary>
public sealed record Config
{
    public required string Provider { get; init; }      // "ollama" | "cloud"
    public required string Model { get; init; }
    public string? OllamaEndpoint { get; init; }
    public string? CloudBaseUrl { get; init; }
    public string? CloudApiKey { get; init; }
    public string? Dsn { get; init; }

    /// <summary>Local-only mode: no cloud provider, no telemetry egress.</summary>
    public bool LocalOnly { get; init; }

    /// <summary>Explicit opt-in for sending traces to Sentry.</summary>
    public bool TelemetryConsent { get; init; }

    /// <summary>Include prompt/response text in spans. Off by default (NOVA privacy rule).</summary>
    public bool RecordContent { get; init; }

    public static Config FromEnvironment()
    {
        LoadDotEnv();

        var provider = (Environment.GetEnvironmentVariable("NOVA_PROVIDER") ?? "ollama").ToLowerInvariant();
        var localOnly = Env("NOVA_LOCAL_ONLY") == "1";
        var consent = Env("NOVA_TELEMETRY_CONSENT") == "1";

        var cfg = new Config
        {
            Provider = localOnly ? "ollama" : provider,
            Model = Env("NOVA_MODEL") ?? (provider == "cloud"
                ? Env("NOVA_CLOUD_MODEL") ?? "gpt-4o-mini"
                : "qwen3.5:4b"),
            OllamaEndpoint = Env("NOVA_OLLAMA_ENDPOINT") ?? "http://localhost:11434",
            CloudBaseUrl = Env("NOVA_CLOUD_BASE_URL"),
            CloudApiKey = Env("NOVA_CLOUD_API_KEY"),
            Dsn = Env("SENTRY_DSN"),
            LocalOnly = localOnly,
            TelemetryConsent = consent && !localOnly,
            RecordContent = Env("NOVA_TELEMETRY_CONTENT") == "1",
        };

        return cfg;
    }

    private static string? Env(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    /// <summary>Minimal .env loader. Real environment variables always win.</summary>
    private static void LoadDotEnv(string path = ".env")
    {
        if (!File.Exists(path)) return;

        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim().Trim('"');

            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key, value);
        }
    }
}
