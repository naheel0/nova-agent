using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Core.Settings;
using Nova.Infrastructure.Agent;
using Nova.Infrastructure.Database;
using Nova.Infrastructure.Documents;
using Nova.Infrastructure.Embeddings;
using Nova.Infrastructure.Providers;
using Nova.Infrastructure.Security;
using Nova.Infrastructure.Storage;
using Nova.Infrastructure.Tools;
using Nova.Infrastructure.Vector;
using Nova.Observability;
using NOVA.App.Services;

namespace NOVA.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        try
        {
            return CreateCore();
        }
        catch (Exception ex)
        {
            // A WinUI startup crash is otherwise silent. Leave evidence on disk.
            try
            {
                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVA");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "startup-error.log"), ex.ToString());
            }
            catch { /* nothing left to do */ }

            throw;
        }
    }

    private static MauiApp CreateCore()
    {
        DotEnv.LoadFromAncestors();

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        builder.Logging.AddProvider(new FileLoggerProvider(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NOVA", "ui.log")));

        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVA");
        Directory.CreateDirectory(dataDirectory);

        // ---- persistence -------------------------------------------------
        // The console harness (NOVA.Agent) owns nova.db with its own schema; keep the
        // desktop app's database separate so both can run on the same machine.
        builder.Services.AddDbContextFactory<NovaDbContext>(options =>
            options.UseSqlite($"Data Source={Path.Combine(dataDirectory, "nova-app.db")}"));

        builder.Services.AddSingleton<ISecretStore>(_ => new DpapiSecretStore());
        builder.Services.AddSingleton<ISettingsStore>(_ => new JsonSettingsStore());

        // ---- local-first services ----------------------------------------
        builder.Services.AddSingleton<IPrivacyService, PrivacyService>();
        builder.Services.AddSingleton<IConversationStore, ConversationStore>();
        builder.Services.AddSingleton<IProviderCatalog, ProviderCatalog>();
        builder.Services.AddSingleton<IMemoryStore, MemoryStore>();
        builder.Services.AddSingleton<IEmbeddingService>(_ => new HashingEmbedder());
        builder.Services.AddSingleton<IVectorStore, SqliteVectorStore>();
        builder.Services.AddSingleton<IDocumentParser>(_ => DocumentParserRegistry.CreateDefault());
        builder.Services.AddSingleton<IDocumentService, DocumentService>();
        builder.Services.AddSingleton<IToolCatalog, ToolCatalog>();
        builder.Services.AddSingleton<IProviderFactory, ProviderFactory>();
        builder.Services.AddSingleton<IChatAgent, ChatAgent>();
        builder.Services.AddSingleton<IDataPortability, DataPortability>();
        builder.Services.AddSingleton(_ => new LocalTraceStore());

        var app = builder.Build();

        // ---- first-run initialisation ------------------------------------
        // Run on the thread pool: CreateMauiApp executes on the UI thread, and
        // blocking on async file/SQLite work there deadlocks the dispatcher.
        var services = app.Services;
        Task.Run(async () =>
        {
            var settings = services.GetRequiredService<ISettingsStore>();
            await settings.LoadAsync();

            var current = settings.Current;
            if (string.IsNullOrWhiteSpace(current.SentryDsn))
            {
                var dsn = Environment.GetEnvironmentVariable("SENTRY_DSN");
                if (!string.IsNullOrWhiteSpace(dsn))
                {
                    current.SentryDsn = dsn;
                    await settings.SaveAsync(current);
                }
            }

            var factory = services.GetRequiredService<IDbContextFactory<NovaDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            await DatabaseSeeder.EnsureSeededAsync(
                db,
                services.GetRequiredService<IProviderCatalog>(),
                settings);

            await SeedCloudFromEnvironmentAsync(services, settings);

            SentryBootstrap.TryInit(settings.Current, settings.Current.LocalOnlyMode);
        }).GetAwaiter().GetResult();

        return app;
    }

    /// <summary>
    /// Development convenience: if NOVA_CLOUD_API_KEY and NOVA_CLOUD_BASE_URL are
    /// present, register that OpenAI-compatible endpoint. Cloud use still requires
    /// NOVA_CLOUD_CONSENT=1 — nothing is granted silently.
    /// </summary>
    private static async Task SeedCloudFromEnvironmentAsync(IServiceProvider services, ISettingsStore settings)
    {
        var baseUrl = Environment.GetEnvironmentVariable("NOVA_CLOUD_BASE_URL");
        var apiKey = Environment.GetEnvironmentVariable("NOVA_CLOUD_API_KEY");
        var modelName = Environment.GetEnvironmentVariable("NOVA_CLOUD_MODEL")
                        ?? "deepseek/deepseek-v4.1-flash-1017-free";

        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(apiKey)) return;

        var catalog = services.GetRequiredService<IProviderCatalog>();
        var secrets = services.GetRequiredService<ISecretStore>();

        var provider = (await catalog.GetProvidersAsync())
            .FirstOrDefault(p => string.Equals(p.BaseUrl, baseUrl, StringComparison.OrdinalIgnoreCase)
                                 && p.ProviderType == ProviderKind.Custom);

        if (provider is null)
        {
            provider = new ProviderRecord
            {
                Name = "TokenRouter (cloud)",
                ProviderType = ProviderKind.Custom,
                BaseUrl = baseUrl,
                Enabled = true,
            };

            await catalog.SaveProviderAsync(provider);
        }

        await secrets.SetAsync(ProviderFactory.SecretKeyFor(provider.Id), apiKey);

        var models = await catalog.GetModelsAsync(provider.Id);
        if (models.All(m => m.ModelName != modelName))
        {
            await catalog.SaveModelAsync(new ModelRecord
            {
                ProviderId = provider.Id,
                ModelName = modelName,
                DisplayName = modelName,
                IsDefault = models.Count == 0,
                Capabilities = """["tools","streaming"]""",
            });
        }

        if (Environment.GetEnvironmentVariable("NOVA_CLOUD_CONSENT") != "1") return;

        var current = settings.Current;
        current.DefaultProviderId = provider.Id;
        current.DefaultModel = modelName;
        current.CloudConsentGranted = true;
        await settings.SaveAsync(current);
    }
}
