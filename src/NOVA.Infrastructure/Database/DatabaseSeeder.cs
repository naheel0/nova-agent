using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Infrastructure.Providers;

namespace Nova.Infrastructure.Database;

/// <summary>Creates the local database and the default local provider on first run.</summary>
public static class DatabaseSeeder
{
    public static async Task EnsureSeededAsync(
        NovaDbContext db,
        IProviderCatalog providers,
        ISettingsStore settings,
        CancellationToken ct = default)
    {
        await db.Database.EnsureCreatedAsync(ct);

        var existing = await providers.GetProvidersAsync(ct);
        if (existing.Count > 0) return;

        var ollama = new ProviderRecord
        {
            Name = "Ollama (local)",
            ProviderType = ProviderKind.Ollama,
            BaseUrl = ProviderKind.DefaultBaseUrl(ProviderKind.Ollama),
            Enabled = true,
        };
        await providers.SaveProviderAsync(ollama, ct);

        await providers.SaveModelAsync(new ModelRecord
        {
            ProviderId = ollama.Id,
            ModelName = "qwen3.5:4b",
            DisplayName = "Qwen 3.5 4B (local)",
            IsDefault = true,
            Capabilities = """["tools","streaming"]""",
        }, ct);

        // Default to the local provider; cloud is opt-in per the privacy model.
        var current = settings.Current;
        current.DefaultProviderId = ollama.Id;
        current.DefaultModel = "qwen3.5:4b";
        await settings.SaveAsync(current, ct);
    }
}
