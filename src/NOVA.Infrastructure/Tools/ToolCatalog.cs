using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Nova.Core.Abstractions;
using Nova.Core.Models;
using Nova.Core.Settings;
using Nova.Infrastructure.Database;

namespace Nova.Infrastructure.Tools;

/// <summary>What a tool needs before it may run. Dangerous tools require user confirmation.</summary>
public sealed record ToolPermission(string Name, string Description, bool RequiresConfirmation);

public interface IToolPermissionGate
{
    Task<bool> RequestAsync(ToolPermission permission, CancellationToken ct = default);
}

/// <summary>Default gate for the initial, read-only local tool set: everything is allowed.</summary>
public sealed class AllowAllToolGate : IToolPermissionGate
{
    public Task<bool> RequestAsync(ToolPermission permission, CancellationToken ct = default) => Task.FromResult(true);
}

public sealed class ToolCatalog(
    IConversationStore conversations,
    IDocumentService documents,
    IMemoryStore memories,
    ISettingsStore settings,
    IDbContextFactory<NovaDbContext> factory) : IToolCatalog
{
    public IList<AITool> CreateTools(string? conversationId)
    {
        var cid = conversationId ?? "";
        var current = settings.Current;

        return
        [
            AIFunctionFactory.Create(
                (string expression) => Wrap("calculate", cid, () => SafeEvaluate(expression)),
                "calculate",
                "Evaluates arithmetic: numbers, + - * / ( ) %, sqrt(n) and n**m."),

            AIFunctionFactory.Create(
                () => Wrap("get_time", cid, () => DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)),
                "get_time",
                "Returns the current local date and time."),

            AIFunctionFactory.Create(
                async (string question) => await WrapAsync("document_search", cid,
                    async () => string.Join("\n---\n", (await documents.RetrieveAsync(question, 4))
                        .Select(r => $"[{r.DocumentName}] {r.Chunk.Text}"))),
                "document_search",
                "Searches the user's locally indexed documents and returns matching excerpts."),

            AIFunctionFactory.Create(
                async (string term) => await WrapAsync("conversation_search", cid,
                    async () => string.Join("\n", (await conversations.SearchAsync(term))
                        .Take(5).Select(m => $"[{m.CreatedAt:u}] {m.Role}: {m.Content}"))),
                "conversation_search",
                "Searches past chat messages for a term."),

            AIFunctionFactory.Create(
                (string path) => Wrap("file_metadata", cid, () => FileMetadata(path, current)),
                "file_metadata",
                "Returns size and timestamps for a file inside an allowed folder."),

            AIFunctionFactory.Create(
                async (string text) => await WrapAsync("save_note", cid, () => SaveNote(text)),
                "save_note",
                "Saves a short note locally and returns its id."),

            AIFunctionFactory.Create(
                (string text) => Wrap("text_stats", cid, () => TextStats(text)),
                "text_stats",
                "Returns word, line and character counts for a piece of text."),
        ];
    }

    private async Task<string> SaveNote(string text)
    {
        var entry = await memories.AddAsync(text, "note");
        return $"saved note {entry.Id}";
    }

    private static string TextStats(string text)
    {
        var words = Regex.Split(text.Trim(), @"\s+").Count(w => w.Length > 0);
        var lines = text.Split('\n').Length;
        return $"{words} words, {lines} lines, {text.Length} characters";
    }

    private static string FileMetadata(string path, NovaSettings settings)
    {
        var full = Path.GetFullPath(path);
        var roots = settings.AllowedFileRoots.Count > 0
            ? settings.AllowedFileRoots
            : [Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)];

        var inside = roots.Any(r => full.StartsWith(Path.GetFullPath(r), StringComparison.OrdinalIgnoreCase));
        if (!inside)
            return "error: file is outside the allowed folders.";

        if (!File.Exists(full)) return "error: file not found.";

        var info = new FileInfo(full);
        return $"{info.Name}: {info.Length} bytes, created {info.CreationTimeUtc:u}, modified {info.LastWriteTimeUtc:u}";
    }

    /// <summary>Arithmetic only — a calculator must not become a code-execution hole.</summary>
    public static string SafeEvaluate(string expression)
    {
        expression = Regex.Replace(
            expression,
            @"sqrt\(\s*([0-9.]+)\s*\)",
            m => Math.Sqrt(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                      .ToString("R", CultureInfo.InvariantCulture));

        expression = Regex.Replace(
            expression,
            @"([0-9.]+)\s*(?:\*\*|\^)\s*([0-9.]+)",
            m => Math.Pow(
                    double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                    double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
                 .ToString("R", CultureInfo.InvariantCulture));

        if (expression.Any(c => !"0123456789+-*/(). %".Contains(c)))
            return $"error: '{expression}' contains unsupported characters. Use numbers, + - * / ( ) %, sqrt(n) or n**m.";

        try
        {
            var value = new DataTable().Compute(expression, null);
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "0";
        }
        catch (Exception ex)
        {
            return $"error: {ex.Message}. Use plain arithmetic, e.g. (2+3)*4 or sqrt(2).";
        }
    }

    private string Wrap(string tool, string conversationId, Func<string> action)
    {
        var started = DateTimeOffset.UtcNow;
        try
        {
            var result = action();
            Record(tool, conversationId, "ok", started).GetAwaiter().GetResult();
            return result;
        }
        catch (Exception ex)
        {
            Record(tool, conversationId, "error", started).GetAwaiter().GetResult();
            return $"error: {ex.Message}";
        }
    }

    private async Task<string> WrapAsync(string tool, string conversationId, Func<Task<string>> action)
    {
        var started = DateTimeOffset.UtcNow;
        try
        {
            var result = await action();
            await Record(tool, conversationId, "ok", started);
            return string.IsNullOrWhiteSpace(result) ? "no results" : result;
        }
        catch (Exception ex)
        {
            await Record(tool, conversationId, "error", started);
            return $"error: {ex.Message}";
        }
    }

    private async Task Record(string tool, string conversationId, string status, DateTimeOffset started)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            db.ToolExecutions.Add(new ToolExecution
            {
                ToolName = tool,
                ConversationId = conversationId,
                Status = status,
                StartedAt = started,
                CompletedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        catch
        {
            // Telemetry bookkeeping must never break a tool call.
        }
    }
}
