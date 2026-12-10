using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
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
        // Resolve sqrt(n) before handing the rest to DataTable.
        expression = Regex.Replace(
            expression,
            @"sqrt\(\s*([0-9.]+)\s*\)",
            m => Math.Sqrt(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                      .ToString("R", CultureInfo.InvariantCulture));

        // LLMs write powers as x**y or x^y; DataTable only understands arithmetic.
        // ponytail: single pass — nested powers would need a loop, not worth it here.
        expression = Regex.Replace(
            expression,
            @"([0-9.]+)\s*(?:\*\*|\^)\s*([0-9.]+)",
            m => Math.Pow(
                    double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                    double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
                 .ToString("R", CultureInfo.InvariantCulture));

        if (expression.Any(c => !"0123456789+-*/(). %".Contains(c)))
            // Return an error the model can act on; throwing just makes it guess again.
            return $"error: '{expression}' contains unsupported characters. " +
                   "Use only numbers, + - * / ( ) %, sqrt(n) or n**m.";

        try
        {
            var value = new DataTable().Compute(expression, null);
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "0";
        }
        catch (Exception ex)
        {
            // A thrown exception becomes an error span and the model retries blind.
            return $"error: {ex.Message}. Use plain arithmetic, e.g. (2+3)*4 or sqrt(2).";
        }
    }
}
