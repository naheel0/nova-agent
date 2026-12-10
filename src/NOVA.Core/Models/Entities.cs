namespace Nova.Core.Models;

public sealed class Conversation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "New chat";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool Archived { get; set; }
}

public sealed class Message
{
    public long Id { get; set; }
    public string ConversationId { get; set; } = "";
    public string Role { get; set; } = MessageRole.User;
    public string Content { get; set; } = "";
    public string? ProviderId { get; set; }
    public string? ModelId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int? TokenCount { get; set; }
    public string Status { get; set; } = "complete";
}

public static class MessageRole
{
    public const string System = "system";
    public const string User = "user";
    public const string Assistant = "assistant";
    public const string Tool = "tool";
}

public sealed class ProviderRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string ProviderType { get; set; } = ProviderKind.Ollama;
    public string BaseUrl { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ModelRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ProviderId { get; set; } = "";
    public string ModelName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string ModelType { get; set; } = "chat";
    public bool IsDefault { get; set; }
    /// <summary>JSON array of capability flags, e.g. ["tools","vision"].</summary>
    public string Capabilities { get; set; } = "[]";
}

public sealed class MemoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Content { get; set; } = "";
    public string Category { get; set; } = "general";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool Enabled { get; set; } = true;
}

public sealed class Document
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FileName { get; set; } = "";
    public string LocalPath { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public DateTimeOffset? IndexedAt { get; set; }
    public string Status { get; set; } = DocumentStatus.Pending;
}

public sealed class DocumentChunk
{
    public long Id { get; set; }
    public string DocumentId { get; set; } = "";
    public int ChunkIndex { get; set; }
    public string Text { get; set; } = "";
    public byte[]? Embedding { get; set; }
}

public sealed class ToolExecution
{
    public long Id { get; set; }
    public string ToolName { get; set; } = "";
    public string? ConversationId { get; set; }
    public string Status { get; set; } = "ok";
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public bool PermissionGranted { get; set; } = true;
}

public sealed class PrivacyEvent
{
    public long Id { get; set; }
    public string EventType { get; set; } = "";
    public string? Provider { get; set; }
    public string? Model { get; set; }
    public string DataCategory { get; set; } = "";
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public string ConsentStatus { get; set; } = "granted";
}

public static class DocumentStatus
{
    public const string Pending = "pending";
    public const string Indexed = "indexed";
    public const string Failed = "failed";
}
