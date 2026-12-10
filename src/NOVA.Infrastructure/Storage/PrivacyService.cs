using Microsoft.EntityFrameworkCore;
using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Infrastructure.Database;

namespace Nova.Infrastructure.Storage;

/// <summary>
/// Central enforcement for NOVA's privacy rules. Everything that could send data
/// off the machine asks this type first.
/// </summary>
public sealed class PrivacyService(ISettingsStore settings, IDbContextFactory<NovaDbContext> factory) : IPrivacyService
{
    public bool IsLocalOnly => settings.Current.LocalOnlyMode;

    public bool IsTelemetryAllowed =>
        !settings.Current.LocalOnlyMode && settings.Current.TelemetryEnabled;

    public bool IsCloudAllowed =>
        !settings.Current.LocalOnlyMode && settings.Current.CloudConsentGranted;

    public void RequireCloudConsent()
    {
        if (settings.Current.LocalOnlyMode)
            throw new InvalidOperationException("Local-only mode is on. Cloud providers are disabled.");
        if (!settings.Current.CloudConsentGranted)
            throw new InvalidOperationException("Cloud use requires explicit consent (Settings → Privacy).");
    }

    public async Task RecordAsync(PrivacyEvent evt, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.PrivacyEvents.Add(evt);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PrivacyEvent>> RecentAsync(int count = 50, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.PrivacyEvents.AsNoTracking()
            .OrderByDescending(e => e.Timestamp)
            .Take(Math.Clamp(count, 1, 500))
            .ToListAsync(ct);
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.PrivacyEvents.RemoveRange(db.PrivacyEvents);
        await db.SaveChangesAsync(ct);
    }
}

public static class PrivacyEventType
{
    public const string CloudRequest = "cloud_request";
    public const string TelemetryEnabled = "telemetry_enabled";
    public const string TelemetryDisabled = "telemetry_disabled";
    public const string LocalOnlyOn = "local_only_on";
    public const string LocalOnlyOff = "local_only_off";
    public const string DocumentUpload = "document_upload";
    public const string ConsentGranted = "consent_granted";
    public const string ConsentRevoked = "consent_revoked";
    public const string DataExported = "data_exported";
    public const string DataDeleted = "data_deleted";
}
