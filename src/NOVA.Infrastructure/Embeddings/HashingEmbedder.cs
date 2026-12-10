using System.Text.Json;
using Nova.Core.Abstractions;

namespace Nova.Infrastructure.Embeddings;

/// <summary>
/// Fully local, dependency-free embedder based on signed feature hashing over word
/// unigrams, bigrams and character trigrams.
///
/// ponytail: this is lexical, not semantic. It finds "invoice" near "invoice" but not
/// "bill". Swap in a real local embedding model (e.g. all-MiniLM) when retrieval
/// quality matters more than zero-download offline operation.
/// </summary>
public sealed class HashingEmbedder(int dimensions = 384) : IEmbeddingService
{
    public int Dimensions { get; } = dimensions;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) =>
        Task.FromResult(Embed(text));

    public float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        if (string.IsNullOrWhiteSpace(text)) return vector;

        var words = Tokenize(text);
        foreach (var word in words)
        {
            Add(vector, "w:" + word, 1.0f);
            Add(vector, "c:" + word[..Math.Min(4, word.Length)], 0.5f);
        }

        for (var i = 0; i < words.Count - 1; i++)
            Add(vector, "b:" + words[i] + "_" + words[i + 1], 0.7f);

        Normalize(vector);
        return vector;
    }

    private void Add(float[] vector, string feature, float weight)
    {
        var hash = StableHash(feature);
        var index = (int)(hash % (uint)Dimensions);
        var sign = ((hash >> 31) & 1) == 0 ? 1f : -1f;   // signed hashing reduces collisions bias
        vector[index] += sign * weight;
    }

    private static uint StableHash(string value)
    {
        // FNV-1a: deterministic across runs and machines.
        var hash = 2166136261u;
        foreach (var c in value)
        {
            hash ^= c;
            hash *= 16777619u;
        }
        return hash;
    }

    private static List<string> Tokenize(string text)
    {
        var words = new List<string>();
        var buffer = new System.Text.StringBuilder();

        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) { buffer.Append(c); continue; }
            if (buffer.Length > 0) { words.Add(buffer.ToString()); buffer.Clear(); }
        }
        if (buffer.Length > 0) words.Add(buffer.ToString());
        return words;
    }

    private static void Normalize(float[] vector)
    {
        double sumSquares = 0;
        foreach (var v in vector) sumSquares += v * v;

        var norm = Math.Sqrt(sumSquares);
        if (norm < 1e-6) return;
        for (var i = 0; i < vector.Length; i++) vector[i] = (float)(vector[i] / norm);
    }
}
