using Microsoft.Extensions.AI;
using Nova.Core.Models;
using Nova.Core.Settings;

namespace Nova.Core.Abstractions;

/// <summary>OS-protected credential storage. Never plaintext on disk.</summary>
public interface ISecretStore
{
    Task SetAsync(string key, string value, CancellationToken ct = default);
    Task<string?> GetAsync(string key, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListAsync(CancellationToken ct = default);
}

/// <summary>User settings, cached in memory and persisted as JSON.</summary>
public interface ISettingsStore
{
    NovaSettings Current { get; }
    Task LoadAsync(CancellationToken ct = default);
    Task SaveAsync(NovaSettings settings, CancellationToken ct = default);
    event Action<NovaSettings>? Changed;
}

public interface IProviderFactory
{
    /// <summary>Build a chat client for the provider/model, or throw if it isn't allowed.</summary>
    IChatClient Create(ProviderRecord provider, string model, NovaSettings settings);
}

public interface IProviderCatalog
{
    Task<IReadOnlyList<ProviderRecord>> GetProvidersAsync(CancellationToken ct = default);
    Task<ProviderRecord?> GetProviderAsync(string id, CancellationToken ct = default);
    Task SaveProviderAsync(ProviderRecord provider, CancellationToken ct = default);
    Task DeleteProviderAsync(string id, CancellationToken ct = default);

    Task<IReadOnlyList<ModelRecord>> GetModelsAsync(string providerId, CancellationToken ct = default);
    Task SaveModelAsync(ModelRecord model, CancellationToken ct = default);
    Task DeleteModelAsync(string id, CancellationToken ct = default);
}

public interface IConversationStore
{
    Task<IReadOnlyList<Conversation>> GetConversationsAsync(bool includeArchived = false, CancellationToken ct = default);
    Task<Conversation?> GetConversationAsync(string id, CancellationToken ct = default);
    Task<Conversation> CreateAsync(string? title = null, CancellationToken ct = default);
    Task RenameAsync(string id, string title, CancellationToken ct = default);
    Task ArchiveAsync(string id, bool archived, CancellationToken ct = default);
    Task DeleteAsync(string id, CancellationToken ct = default);

    Task<IReadOnlyList<Message>> GetMessagesAsync(string conversationId, CancellationToken ct = default);
    Task<Message> AddMessageAsync(Message message, CancellationToken ct = default);
    Task DeleteMessageAsync(long id, CancellationToken ct = default);
    Task<IReadOnlyList<Message>> SearchAsync(string term, CancellationToken ct = default);
}

public interface IMemoryStore
{
    Task<IReadOnlyList<MemoryEntry>> GetAsync(bool onlyEnabled = true, CancellationToken ct = default);
    Task<MemoryEntry> AddAsync(string content, string category = "general", CancellationToken ct = default);
    Task UpdateAsync(MemoryEntry entry, CancellationToken ct = default);
    Task DeleteAsync(string id, CancellationToken ct = default);
    Task ClearAsync(CancellationToken ct = default);
}

public interface IEmbeddingService
{
    int Dimensions { get; }
    Task<float[]> EmbedAsync(string text, CancellationToken ct = default);
}

public sealed record ScoredChunk(DocumentChunk Chunk, double Score, string DocumentName);

public interface IVectorStore
{
    Task AddAsync(IEnumerable<DocumentChunk> chunks, CancellationToken ct = default);
    Task<IReadOnlyList<ScoredChunk>> SearchAsync(float[] query, int topK, CancellationToken ct = default);
    Task RemoveDocumentAsync(string documentId, CancellationToken ct = default);
    Task ClearAsync(CancellationToken ct = default);
}

public interface IDocumentParser
{
    bool CanParse(string fileName);
    Task<string> ExtractAsync(Stream stream, string fileName, CancellationToken ct = default);
}

public interface IDocumentService
{
    Task<IReadOnlyList<Document>> GetDocumentsAsync(CancellationToken ct = default);
    Task<Document> ImportAsync(string filePath, CancellationToken ct = default);
    Task DeleteAsync(string documentId, CancellationToken ct = default);
    Task RebuildAsync(string? documentId = null, CancellationToken ct = default);

    /// <summary>Semantic search over indexed chunks. Callers compose the prompt.</summary>
    Task<IReadOnlyList<ScoredChunk>> RetrieveAsync(string question, int topK = 4, CancellationToken ct = default);
}

public interface IToolCatalog
{
    IList<AITool> CreateTools(string? conversationId);
}

public interface IPrivacyService
{
    bool IsLocalOnly { get; }
    bool IsTelemetryAllowed { get; }
    bool IsCloudAllowed { get; }
    void RequireCloudConsent();
    Task RecordAsync(PrivacyEvent evt, CancellationToken ct = default);
    Task<IReadOnlyList<PrivacyEvent>> RecentAsync(int count = 50, CancellationToken ct = default);
    Task ClearAsync(CancellationToken ct = default);
}

public interface IDataPortability
{
    Task<string> ExportAsync(CancellationToken ct = default);
    Task DeleteAllAsync(CancellationToken ct = default);
}

public sealed record AgentUsage(int InputTokens, int OutputTokens, int ToolCalls, TimeSpan Elapsed);

public sealed record AgentRequest(
    string ConversationId,
    string Prompt,
    ProviderRecord Provider,
    string Model,
    NovaSettings Settings);

public abstract record AgentEvent
{
    public sealed record Delta(string Text) : AgentEvent;
    public sealed record ToolStarted(string Name) : AgentEvent;
    public sealed record ToolFinished(string Name, bool Ok) : AgentEvent;
    public sealed record Completed(string Text, AgentUsage Usage) : AgentEvent;
    public sealed record Failed(string Message) : AgentEvent;
}

public interface IChatAgent
{
    IAsyncEnumerable<AgentEvent> RunAsync(AgentRequest request, CancellationToken ct = default);
}
