using Microsoft.EntityFrameworkCore;
using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Infrastructure.Database;

namespace Nova.Infrastructure.Vector;

/// <summary>
/// Vector index stored in SQLite as BLOBs. Similarity is computed in memory.
///
/// ponytail: O(n) scan per query, fine for a personal document set (hundreds of
/// chunks). Move to sqlite-vec or an ANN index when the corpus exceeds ~50k chunks.
/// </summary>
public sealed class SqliteVectorStore(IDbContextFactory<NovaDbContext> factory) : IVectorStore
{
    public async Task AddAsync(IEnumerable<DocumentChunk> chunks, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.DocumentChunks.AddRange(chunks);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ScoredChunk>> SearchAsync(float[] query, int topK, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        var rows = await db.DocumentChunks.AsNoTracking()
            .Where(c => c.Embedding != null)
            .Join(db.Documents.AsNoTracking(), c => c.DocumentId, d => d.Id,
                  (c, d) => new { Chunk = c, d.FileName })
            .ToListAsync(ct);

        return rows
            .Select(r => new ScoredChunk(r.Chunk, Dot(query, ToFloats(r.Chunk.Embedding!)), r.FileName))
            .OrderByDescending(r => r.Score)
            .Take(Math.Clamp(topK, 1, 50))
            .ToList();
    }

    public async Task RemoveDocumentAsync(string documentId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var chunks = db.DocumentChunks.Where(c => c.DocumentId == documentId);
        db.DocumentChunks.RemoveRange(chunks);
        await db.SaveChangesAsync(ct);
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.DocumentChunks.RemoveRange(db.DocumentChunks);
        await db.SaveChangesAsync(ct);
    }

    private static double Dot(float[] a, float[] b)
    {
        var n = Math.Min(a.Length, b.Length);
        double sum = 0;
        for (var i = 0; i < n; i++) sum += a[i] * b[i];
        return sum;
    }

    public static byte[] ToBytes(float[] vector)
    {
        var bytes = new byte[vector.Length * sizeof(float)];
        Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    public static float[] ToFloats(byte[] bytes)
    {
        var vector = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, vector, 0, bytes.Length);
        return vector;
    }
}
