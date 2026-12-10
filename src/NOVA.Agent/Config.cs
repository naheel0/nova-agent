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

    /// <summary>Verbose Sentry SDK logging — used to prove spans are being created.</summary>
    public bool SentryDebug { get; init; }

    public static Config FromEnvironment()
    {
        LoadDotEnv();

        var requested = (Environment.GetEnvironmentVariable("NOVA_PROVIDER") ?? "ollama").ToLowerInvariant();
        var localOnly = Env("NOVA_LOCAL_ONLY") == "1";
        var consent = Env("NOVA_TELEMETRY_CONSENT") == "1";

        // Local-only mode overrides the provider, so resolve the effective provider
        // BEFORE picking a model — otherwise we send a cloud model name to Ollama.
        var provider = localOnly ? "ollama" : requested;

        var cfg = new Config
        {
            Provider = provider,
            // Model names are provider-specific: a local tag can't resolve on a cloud API.
            Model = provider == "cloud"
                ? Env("NOVA_CLOUD_MODEL") ?? Env("NOVA_MODEL") ?? "gpt-4o-mini"
                : Env("NOVA_MODEL") ?? "qwen3.5:4b",
            OllamaEndpoint = Env("NOVA_OLLAMA_ENDPOINT") ?? "http://localhost:11434",
            CloudBaseUrl = Env("NOVA_CLOUD_BASE_URL"),
            CloudApiKey = Env("NOVA_CLOUD_API_KEY"),
            Dsn = Env("SENTRY_DSN"),
            LocalOnly = localOnly,
            TelemetryConsent = consent && !localOnly,
            RecordContent = Env("NOVA_TELEMETRY_CONTENT") == "1",
            SentryDebug = Env("NOVA_SENTRY_DEBUG") == "1",
        };

        return cfg;
    }

    private static string? Env(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    /// <summary>Minimal .env loader. Real environment variables always win.</summary>
    private static void LoadDotEnv()
    {
        // dotnet run sets the CWD to the project folder, so walk up to the repo root.
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate))
            {
                ApplyEnvFile(candidate);
                return;
            }
            dir = dir.Parent;
        }
    }

    private static void ApplyEnvFile(string path)
    {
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
