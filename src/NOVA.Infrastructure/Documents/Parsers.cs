using System.Text;
using DocumentFormat.OpenXml.Packaging;
using Nova.Core.Abstractions;
using UglyToad.PdfPig;

namespace Nova.Infrastructure.Documents;

/// <summary>Plain text-ish formats: TXT, MD, CSV, JSON, LOG.</summary>
public sealed class TextDocumentParser : IDocumentParser
{
    private static readonly string[] Extensions = [".txt", ".md", ".csv", ".json", ".log", ".xml", ".yaml", ".yml"];

    public bool CanParse(string fileName) =>
        Extensions.Contains(Path.GetExtension(fileName).ToLowerInvariant());

    public async Task<string> ExtractAsync(Stream stream, string fileName, CancellationToken ct = default)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        return await reader.ReadToEndAsync(ct);
    }
}

public sealed class PdfDocumentParser : IDocumentParser
{
    public bool CanParse(string fileName) =>
        string.Equals(Path.GetExtension(fileName), ".pdf", StringComparison.OrdinalIgnoreCase);

    public Task<string> ExtractAsync(Stream stream, string fileName, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        buffer.Position = 0;

        using var pdf = PdfDocument.Open(buffer);
        var text = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            text.AppendLine(page.Text);
        }
        return Task.FromResult(text.ToString());
    }
}

public sealed class DocxDocumentParser : IDocumentParser
{
    public bool CanParse(string fileName) =>
        string.Equals(Path.GetExtension(fileName), ".docx", StringComparison.OrdinalIgnoreCase);

    public Task<string> ExtractAsync(Stream stream, string fileName, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        buffer.Position = 0;

        using var doc = WordprocessingDocument.Open(buffer, false);
        var body = doc.MainDocumentPart?.Document?.Body;
        return Task.FromResult(body?.InnerText ?? "");
    }
}

public sealed class DocumentParserRegistry(params IDocumentParser[] parsers) : IDocumentParser
{
    public bool CanParse(string fileName) => parsers.Any(p => p.CanParse(fileName));

    public async Task<string> ExtractAsync(Stream stream, string fileName, CancellationToken ct = default)
    {
        var parser = parsers.FirstOrDefault(p => p.CanParse(fileName))
                     ?? throw new NotSupportedException($"No parser for '{Path.GetExtension(fileName)}'.");
        return await parser.ExtractAsync(stream, fileName, ct);
    }

    public static DocumentParserRegistry CreateDefault() =>
        new(new TextDocumentParser(), new PdfDocumentParser(), new DocxDocumentParser());
}
