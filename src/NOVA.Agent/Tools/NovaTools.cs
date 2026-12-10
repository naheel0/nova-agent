using System.Data;
using Microsoft.Extensions.AI;

namespace Nova.Agent;

/// <summary>
/// The local tool set from spec §10. All tools run in-process — no network,
/// which is why NOVA can offer them in local-only mode.
/// </summary>
public static class NovaTools
{
    public static IList<AITool> Create(Storage store) =>
    [
        AIFunctionFactory.Create(
            (string expression) => SafeEvaluate(expression),
            "calculate",
            "Evaluates a basic arithmetic expression, e.g. '(2+3)*4'. Use for any math."),

        AIFunctionFactory.Create(
            () => DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"),
            "get_time",
            "Returns the current UTC date and time."),

        AIFunctionFactory.Create(
            (string query) => store.SearchNotes(query),
            "search_notes",
            "Searches the user's saved local notes for a keyword and returns matches."),

        AIFunctionFactory.Create(
            (string text) => store.SaveNote(text),
            "save_note",
            "Saves a short note to the local database and returns its id."),
    ];

    /// <summary>Arithmetic only — a calculator must not become a code-execution hole.</summary>
    private static string SafeEvaluate(string expression)
    {
        if (expression.Any(c => !"0123456789+-*/(). %".Contains(c)))
            throw new ArgumentException($"unsupported character in expression: {expression}");

        var value = new DataTable().Compute(expression, null);
        return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "0";
    }
}
