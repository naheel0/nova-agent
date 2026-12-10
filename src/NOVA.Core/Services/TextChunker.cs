namespace Nova.Core.Services;

/// <summary>
/// Splits extracted document text into overlapping chunks. Pure and synchronous so
/// it can be unit tested without a model or a database.
/// </summary>
public static class TextChunker
{
    public const int DefaultMaxChars = 1200;
    public const int DefaultOverlap = 150;

    public static IReadOnlyList<string> Chunk(string text, int maxChars = DefaultMaxChars, int overlap = DefaultOverlap)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (maxChars < 100) throw new ArgumentOutOfRangeException(nameof(maxChars));
        if (overlap < 0 || overlap >= maxChars) throw new ArgumentOutOfRangeException(nameof(overlap));

        var normalized = text.Replace("\r\n", "\n").Trim();
        if (normalized.Length == 0) return [];

        var chunks = new List<string>();
        var start = 0;

        while (start < normalized.Length)
        {
            var length = Math.Min(maxChars, normalized.Length - start);

            // Prefer to end on a paragraph or sentence boundary.
            if (start + length < normalized.Length)
            {
                var window = normalized.AsSpan(start, length);
                var cut = window.LastIndexOf("\n\n");
                if (cut < maxChars / 2) cut = window.LastIndexOf(". ");
                if (cut > maxChars / 2) length = cut + 1;
            }

            chunks.Add(normalized.Substring(start, length).Trim());
            if (start + length >= normalized.Length) break;

            start += Math.Max(1, length - overlap);
        }

        return chunks;
    }

    /// <summary>Rough token estimate for budgeting; good enough for prompts, not for billing.</summary>
    public static int EstimateTokens(string text) => (text.Length + 3) / 4;
}
