using Nova.Core.Models;
using Nova.Core.Services;
using Nova.Core.Settings;
using Nova.Infrastructure.Embeddings;
using Nova.Infrastructure.Tools;

namespace Nova.Tests;

public class SafeEvaluateTests
{
    [Theory]
    [InlineData("2+2", "4")]
    [InlineData("(17*23)+5", "396")]
    [InlineData("(2+3)*4", "20")]
    [InlineData("100/8", "12.5")]
    [InlineData("2**10", "1024")]
    public void Computes_arithmetic(string expression, string expected)
    {
        Assert.Equal(expected, ToolCatalog.SafeEvaluate(expression));
    }

    [Fact]
    public void Computes_square_root()
    {
        var result = ToolCatalog.SafeEvaluate("sqrt(2)");
        Assert.StartsWith("1.4142", result);
    }

    [Fact]
    public void Computes_expression_containing_square_root()
    {
        var result = double.Parse(ToolCatalog.SafeEvaluate("sqrt(2)+1"));
        Assert.InRange(result, 2.4142, 2.4143);
    }

    [Theory]
    [InlineData("System.IO.File.Delete('x')")]
    [InlineData("2+2; whoami")]
    [InlineData("__import__('os')")]
    public void Refuses_anything_that_is_not_arithmetic(string expression)
    {
        Assert.StartsWith("error:", ToolCatalog.SafeEvaluate(expression));
    }
}

public class TextChunkerTests
{
    [Fact]
    public void Empty_text_produces_no_chunks()
    {
        Assert.Empty(TextChunker.Chunk("   \r\n  "));
    }

    [Fact]
    public void Long_text_is_split_within_the_limit()
    {
        var text = string.Join(" ", Enumerable.Repeat("sentence about invoices and dates.", 400));
        var chunks = TextChunker.Chunk(text, maxChars: 500, overlap: 50);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.InRange(c.Length, 1, 500));
        Assert.All(chunks, c => Assert.False(string.IsNullOrWhiteSpace(c)));
    }

    [Fact]
    public void Prefers_paragraph_boundaries()
    {
        var text = new string('a', 300) + "\n\n" + new string('b', 400);
        var chunks = TextChunker.Chunk(text, maxChars: 500, overlap: 20);

        Assert.Equal(2, chunks.Count);
        Assert.StartsWith("aaa", chunks[0]);
        Assert.Contains(new string('b', 100), chunks[1]);
    }

    [Fact]
    public void Token_estimate_is_positive()
    {
        Assert.True(TextChunker.EstimateTokens("hello world") >= 2);
    }
}

public class HashingEmbedderTests
{
    [Fact]
    public async Task Is_deterministic_for_the_same_text()
    {
        var embedder = new HashingEmbedder();
        var a = await embedder.EmbedAsync("review pull request 42 tomorrow");
        var b = await embedder.EmbedAsync("review pull request 42 tomorrow");

        Assert.Equal(a, b);
    }

    [Fact]
    public async Task Is_normalised()
    {
        var embedder = new HashingEmbedder();
        var vector = await embedder.EmbedAsync("local first privacy assistant");

        var norm = Math.Sqrt(vector.Sum(v => v * v));
        Assert.InRange(norm, 0.999, 1.001);
    }

    [Fact]
    public async Task Related_text_scores_higher_than_unrelated_text()
    {
        var embedder = new HashingEmbedder();
        var query = await embedder.EmbedAsync("invoice due date");

        var related = await embedder.EmbedAsync("the invoice has a due date next week");
        var unrelated = await embedder.EmbedAsync("photosynthesis converts light into sugar");

        Assert.True(Dot(query, related) > Dot(query, unrelated));
    }

    private static double Dot(float[] a, float[] b) =>
        a.Zip(b, (x, y) => x * y).Sum();
}

public class SettingsDefaultsTests
{
    [Fact]
    public void Privacy_is_off_by_default()
    {
        var settings = new NovaSettings();

        Assert.False(settings.TelemetryEnabled);
        Assert.False(settings.LocalOnlyMode);
        Assert.False(settings.CapturePromptContentInTelemetry);
        Assert.False(settings.CloudConsentGranted);
    }

    [Fact]
    public void Memory_is_on_by_default()
    {
        Assert.True(new NovaSettings().MemoryEnabled);
    }

    [Theory]
    [InlineData(ProviderKind.Ollama, false)]
    [InlineData(ProviderKind.OpenAI, true)]
    [InlineData(ProviderKind.DeepSeek, true)]
    [InlineData(ProviderKind.Custom, true)]
    public void Provider_kinds_are_classified(string kind, bool isCloud)
    {
        Assert.Equal(isCloud, ProviderKind.IsCloud(kind));
    }
}
