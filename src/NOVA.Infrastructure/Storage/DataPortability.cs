using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nova.Core.Abstractions;
using Nova.Infrastructure.Database;

namespace Nova.Infrastructure.Storage;

public sealed class DataPortability(
    IDbContextFactory<NovaDbContext> factory,
    IPrivacyService privacy) : IDataPortability
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public async Task<string> ExportAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        var payload = new
        {
            exportedAt = DateTimeOffset.UtcNow,
            conversations = await db.Conversations.AsNoTracking().ToListAsync(ct),
            messages = await db.Messages.AsNoTracking().ToListAsync(ct),
            memories = await db.Memories.AsNoTracking().ToListAsync(ct),
            documents = await db.Documents.AsNoTracking()
                .Select(d => new { d.Id, d.FileName, d.Status, d.IndexedAt })
                .ToListAsync(ct),
            providers = await db.Providers.AsNoTracking()
                .Select(p => new { p.Id, p.Name, p.ProviderType })   // never export keys
                .ToListAsync(ct),
            toolExecutions = await db.ToolExecutions.AsNoTracking().ToListAsync(ct),
            privacyEvents = await db.PrivacyEvents.AsNoTracking().ToListAsync(ct),
        };

        await privacy.RecordAsync(new() { EventType = PrivacyEventType.DataExported, DataCategory = "all" }, ct);
        return JsonSerializer.Serialize(payload, Options);
    }

    public async Task DeleteAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        db.Messages.RemoveRange(db.Messages);
        db.Conversations.RemoveRange(db.Conversations);
        db.Memories.RemoveRange(db.Memories);
        db.DocumentChunks.RemoveRange(db.DocumentChunks);
        db.Documents.RemoveRange(db.Documents);
        db.ToolExecutions.RemoveRange(db.ToolExecutions);
        db.PrivacyEvents.RemoveRange(db.PrivacyEvents);
        await db.SaveChangesAsync(ct);

        // Delete the copied document files too, not just their rows.
        var documentsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVA", "documents");
        if (Directory.Exists(documentsDir))
        {
            foreach (var file in Directory.EnumerateFiles(documentsDir))
            {
                try { File.Delete(file); } catch (IOException) { /* best effort */ }
            }
        }
    }
}
