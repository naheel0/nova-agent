namespace Nova.Core.Settings;

/// <summary>Everything the user can change. Persisted to JSON next to the database.</summary>
public sealed class NovaSettings
{
    public string DefaultProviderId { get; set; } = "";
    public string DefaultModel { get; set; } = "";

    public double Temperature { get; set; } = 0.7;
    public double TopP { get; set; } = 1.0;
    public int MaxOutputTokens { get; set; } = 1024;
    public int ContextSize { get; set; }
    public string SystemPrompt { get; set; } = DefaultSystemPrompt;
    public bool Streaming { get; set; } = true;

    // Privacy
    public bool LocalOnlyMode { get; set; }
    public bool MemoryEnabled { get; set; } = true;
    public bool TelemetryEnabled { get; set; }
    public string? SentryDsn { get; set; }
    public bool CapturePromptContentInTelemetry { get; set; }
    public bool CloudConsentGranted { get; set; }
    public bool AllowDocumentUploadToCloud { get; set; }

    // UI
    public string Theme { get; set; } = "dark";

    /// <summary>Directories the file tools may read. Empty means the user's Documents folder only.</summary>
    public List<string> AllowedFileRoots { get; set; } = new();

    public const string DefaultSystemPrompt =
        """
        You are NOVA, a privacy-first personal assistant running on the user's own machine.
        Use the available tools when they help. Be concise and never invent tool output.
        """;

    public NovaSettings Clone() => (NovaSettings)MemberwiseClone();
}
