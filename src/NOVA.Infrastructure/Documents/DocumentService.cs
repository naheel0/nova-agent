using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Core.Services;
using Nova.Infrastructure.Database;
using Nova.Infrastructure.Vector;

namespace Nova.Infrastructure.Documents;

public sealed class DocumentService(
    IDbContextFactory<NovaDbContext> factory,
    IDocumentParser parser,
    IEmbeddingService embedder,
    IVectorStore vectors) : IDocumentService
{
    private static string DocumentsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVA", "documents");

    public async Task<IReadOnlyList<Document>> GetDocumentsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Documents.AsNoTracking().OrderByDescending(d => d.IndexedAt).ToListAsync(ct);
    }

    public async Task<Document> ImportAsync(string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath)) throw new FileNotFoundException(filePath);
        if (!parser.CanParse(filePath)) throw new NotSupportedException($"Unsupported file type: {Path.GetExtension(filePath)}");

        Directory.CreateDirectory(DocumentsDirectory);
        var destination = Path.Combine(DocumentsDirectory, $"{Guid.NewGuid():N}{Path.GetExtension(filePath)}");
        File.Copy(filePath, destination, overwrite: true);

        var hash = await HashAsync(destination, ct);

        await using var db = await factory.CreateDbContextAsync(ct);
        var existing = await db.Documents.FirstOrDefaultAsync(d => d.ContentHash == hash, ct);
        if (existing is not null)
        {
            File.Delete(destination);
            return existing;   // already indexed, same content
        }

        var document = new Document
        {
            FileName = Path.GetFileName(filePath),
            LocalPath = destination,
            ContentHash = hash,
            Status = DocumentStatus.Pending,
        };
        db.Documents.Add(document);
        await db.SaveChangesAsync(ct);

        await IndexAsync(document, ct);
        return document;
    }

    public async Task DeleteAsync(string documentId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var doc = await db.Documents.FindAsync([documentId], ct);
        if (doc is null) return;

        if (File.Exists(doc.LocalPath))
        {
            try { File.Delete(doc.LocalPath); } catch (IOException) { /* best effort */ }
        }

        await vectors.RemoveDocumentAsync(documentId, ct);
        db.Documents.Remove(doc);
        await db.SaveChangesAsync(ct);
    }

    public async Task RebuildAsync(string? documentId = null, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var docs = documentId is null
            ? await db.Documents.ToListAsync(ct)
            : await db.Documents.Where(d => d.Id == documentId).ToListAsync(ct);

        foreach (var doc in docs)
        {
            await vectors.RemoveDocumentAsync(doc.Id, ct);
            await IndexAsync(doc, ct);
        }
    }

    public async Task<IReadOnlyList<ScoredChunk>> RetrieveAsync(string question, int topK = 4, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(question)) return [];
        var query = await embedder.EmbedAsync(question, ct);
        return await vectors.SearchAsync(query, topK, ct);
    }

    private async Task IndexAsync(Document document, CancellationToken ct)
    {
        try
        {
            await using var stream = File.OpenRead(document.LocalPath);
            var text = await parser.ExtractAsync(stream, document.FileName, ct);

            var chunks = TextChunker.Chunk(text);
            var rows = new List<DocumentChunk>(chunks.Count);

            for (var i = 0; i < chunks.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var embedding = await embedder.EmbedAsync(chunks[i], ct);
                rows.Add(new DocumentChunk
                {
                    DocumentId = document.Id,
                    ChunkIndex = i,
                    Text = chunks[i],
                    Embedding = SqliteVectorStore.ToBytes(embedding),
                });
            }

            if (rows.Count > 0) await vectors.AddAsync(rows, ct);

            await using var db = await factory.CreateDbContextAsync(ct);
            var tracked = await db.Documents.FindAsync([document.Id], ct);
            if (tracked is not null)
            {
                tracked.Status = DocumentStatus.Indexed;
                tracked.IndexedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }
        catch
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var tracked = await db.Documents.FindAsync([document.Id], ct);
            if (tracked is not null)
            {
                tracked.Status = DocumentStatus.Failed;
                await db.SaveChangesAsync(ct);
            }
            throw;
        }
    }

    private static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash);
    }
}
