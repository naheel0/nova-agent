using System.Net;
using System.Text.RegularExpressions;

namespace NOVA.App.Services;

/// <summary>
/// Minimal markdown for assistant replies: fenced code, inline code, bold and
/// italic. Everything is HTML-escaped first, so model output cannot inject tags.
/// </summary>
public static partial class Markdown
{
    public static string ToHtml(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        var html = WebUtility.HtmlEncode(text);

        // Escaped fences (```) become <pre><code>.
        html = Fence().Replace(html, m =>
            "<pre class=\"code-block\"><code>" + m.Groups[1].Value.Trim('\n') + "</code></pre>");

        html = InlineCode().Replace(html, "<code>$1</code>");
        html = Bold().Replace(html, "<strong>$1</strong>");
        html = Italic().Replace(html, "<em>$1</em>");

        return html;
    }

    [GeneratedRegex(@"```[a-zA-Z0-9]*\n?([\s\S]*?)```")]
    private static partial Regex Fence();

    [GeneratedRegex(@"`([^`\n]+)`")]
    private static partial Regex InlineCode();

    [GeneratedRegex(@"\*\*([^*\n]+)\*\*")]
    private static partial Regex Bold();

    [GeneratedRegex(@"(?<![\*\w])\*([^*\n]+)\*(?!\*)")]
    private static partial Regex Italic();
}
