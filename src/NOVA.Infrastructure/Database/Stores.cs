using Microsoft.EntityFrameworkCore;
using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Infrastructure.Database;

namespace Nova.Infrastructure.Database;

public sealed class ConversationStore(IDbContextFactory<NovaDbContext> factory) : IConversationStore
{
    public async Task<IReadOnlyList<Conversation>> GetConversationsAsync(bool includeArchived = false, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var q = db.Conversations.AsNoTracking();
        if (!includeArchived) q = q.Where(c => !c.Archived);
        return await q.OrderByDescending(c => c.UpdatedAt).ToListAsync(ct);
    }

    public async Task<Conversation?> GetConversationAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<Conversation> CreateAsync(string? title = null, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conversation = new Conversation { Title = string.IsNullOrWhiteSpace(title) ? "New chat" : title.Trim() };
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(ct);
        return conversation;
    }

    public async Task RenameAsync(string id, string title, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var c = await db.Conversations.FindAsync([id], ct);
        if (c is null) return;
        c.Title = title.Trim();
        c.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task ArchiveAsync(string id, bool archived, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var c = await db.Conversations.FindAsync([id], ct);
        if (c is null) return;
        c.Archived = archived;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var c = await db.Conversations.FindAsync([id], ct);
        if (c is null) return;
        db.Conversations.Remove(c);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Message>> GetMessagesAsync(string conversationId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.Id)
            .ToListAsync(ct);
    }

    public async Task<Message> AddMessageAsync(Message message, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Messages.Add(message);
        await db.SaveChangesAsync(ct);

        var conversation = await db.Conversations.FindAsync([message.ConversationId], ct);
        if (conversation is not null)
        {
            conversation.UpdatedAt = DateTimeOffset.UtcNow;
            if (conversation.Title == "New chat" && message.Role == MessageRole.User)
            {
                var title = message.Content.Trim();
                conversation.Title = title.Length <= 48 ? title : title[..48].TrimEnd() + "…";
            }
            await db.SaveChangesAsync(ct);
        }
        return message;
    }

    public async Task DeleteMessageAsync(long id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var m = await db.Messages.FindAsync([id], ct);
        if (m is null) return;
        db.Messages.Remove(m);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Message>> SearchAsync(string term, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(term)) return [];
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Messages.AsNoTracking()
            .Where(m => EF.Functions.Like(m.Content, $"%{term}%"))
            .OrderByDescending(m => m.Id)
            .Take(100)
            .ToListAsync(ct);
    }
}

public sealed class ProviderCatalog(IDbContextFactory<NovaDbContext> factory) : IProviderCatalog
{
    public async Task<IReadOnlyList<ProviderRecord>> GetProvidersAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Providers.AsNoTracking().OrderBy(p => p.Name).ToListAsync(ct);
    }

    public async Task<ProviderRecord?> GetProviderAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Providers.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task SaveProviderAsync(ProviderRecord provider, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var existing = await db.Providers.FindAsync([provider.Id], ct);
        if (existing is null) db.Providers.Add(provider);
        else
        {
            existing.Name = provider.Name;
            existing.ProviderType = provider.ProviderType;
            existing.BaseUrl = provider.BaseUrl;
            existing.Enabled = provider.Enabled;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteProviderAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var p = await db.Providers.FindAsync([id], ct);
        if (p is null) return;
        db.Providers.Remove(p);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ModelRecord>> GetModelsAsync(string providerId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Models.AsNoTracking().Where(m => m.ProviderId == providerId).ToListAsync(ct);
    }

    public async Task SaveModelAsync(ModelRecord model, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var existing = await db.Models.FindAsync([model.Id], ct);
        if (existing is null) db.Models.Add(model);
        else
        {
            existing.ModelName = model.ModelName;
            existing.DisplayName = model.DisplayName;
            existing.ModelType = model.ModelType;
            existing.IsDefault = model.IsDefault;
            existing.Capabilities = model.Capabilities;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteModelAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var m = await db.Models.FindAsync([id], ct);
        if (m is null) return;
        db.Models.Remove(m);
        await db.SaveChangesAsync(ct);
    }
}

public sealed class MemoryStore(IDbContextFactory<NovaDbContext> factory) : IMemoryStore
{
    public async Task<IReadOnlyList<MemoryEntry>> GetAsync(bool onlyEnabled = true, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var q = db.Memories.AsNoTracking();
        if (onlyEnabled) q = q.Where(m => m.Enabled);
        return await q.OrderByDescending(m => m.UpdatedAt).ToListAsync(ct);
    }

    public async Task<MemoryEntry> AddAsync(string content, string category = "general", CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = new MemoryEntry { Content = content.Trim(), Category = category };
        db.Memories.Add(entry);
        await db.SaveChangesAsync(ct);
        return entry;
    }

    public async Task UpdateAsync(MemoryEntry entry, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var existing = await db.Memories.FindAsync([entry.Id], ct);
        if (existing is null) return;
        existing.Content = entry.Content;
        existing.Category = entry.Category;
        existing.Enabled = entry.Enabled;
        existing.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var m = await db.Memories.FindAsync([id], ct);
        if (m is null) return;
        db.Memories.Remove(m);
        await db.SaveChangesAsync(ct);
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Memories.RemoveRange(db.Memories);
        await db.SaveChangesAsync(ct);
    }
}
