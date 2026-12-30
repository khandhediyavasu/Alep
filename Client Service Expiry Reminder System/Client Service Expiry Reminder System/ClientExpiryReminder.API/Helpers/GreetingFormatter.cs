using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Turns a greeting's message into HTML or plain text. The message is text with a few marks, which the editor's
/// buttons add: <c>**bold**</c>, <c>*italic*</c>, <c>__underline__</c>, <c>~~strikethrough~~</c> (within one line),
/// and lines starting with <c>- </c> or <c>1. </c> for lists. A blank line starts a new paragraph.
/// Everything else is encoded, so no HTML can be typed in.
/// </summary>
public static partial class GreetingFormatter
{
    private const string BlockStyle = "margin:0 0 14px";

    /// <param name="message">The message, line breaks as \n, placeholders not filled in yet.</param>
    /// <param name="fill">Fills in placeholders. Runs last, so marks inside a client's name stay as they are.</param>
    public static string ToHtml(string message, Func<string, string> fill)
    {
        var html = new StringBuilder();
        foreach (var paragraph in BlankLines().Split(message))
            AppendParagraph(html, paragraph.Split('\n'));
        // Placeholders contain nothing that encoding changes.
        return FillEncoded(html.ToString(), fill);
    }

    /// <summary>The same message without the marks, for email apps that show plain text. Lists keep their "- " and "1. ".</summary>
    public static string ToPlainText(string message, Func<string, string> fill) =>
        fill(string.Join('\n', message.Split('\n').Select(line => Inline(line, html: false))));

    private static void AppendParagraph(StringBuilder html, string[] lines)
    {
        for (var i = 0; i < lines.Length;)
        {
            var kind = KindOf(lines[i]);
            var end = i + 1;
            while (end < lines.Length && KindOf(lines[end]) == kind)
                end++;

            if (kind == LineKind.Text)
            {
                html.Append($"""<p style="{BlockStyle}">""")
                    .AppendJoin("<br>", lines[i..end].Select(l => Inline(WebUtility.HtmlEncode(l), html: true)))
                    .Append("</p>");
            }
            else
            {
                var tag = kind == LineKind.Bullet ? "ul" : "ol";
                var start = kind == LineKind.Number ? $" start=\"{int.Parse(ListMark().Match(lines[i]).Groups["number"].ValueSpan)}\"" : "";
                html.Append($"""<{tag}{start} style="{BlockStyle};padding-left:24px">""");
                foreach (var line in lines[i..end])
                    html.Append("<li>").Append(Inline(WebUtility.HtmlEncode(ListMark().Replace(line, "")), html: true)).Append("</li>");
                html.Append($"</{tag}>");
            }
            i = end;
        }
    }

    private enum LineKind { Text, Bullet, Number }

    private static LineKind KindOf(string line)
    {
        var mark = ListMark().Match(line);
        return !mark.Success ? LineKind.Text : mark.Groups["number"].Success ? LineKind.Number : LineKind.Bullet;
    }

    /// <summary>Replaces the marks by tags (or drops them). Marks inside marks are handled by going into the marked text.</summary>
    private static string Inline(string text, bool html) => Marks().Replace(text, m =>
    {
        foreach (var (group, open, close) in Tags)
        {
            if (m.Groups[group] is { Success: true } inner)
            {
                var content = Inline(inner.Value, html);
                return html ? open + content + close : content;
            }
        }
        return m.Value;
    });

    private static readonly (string Group, string Open, string Close)[] Tags =
    [
        ("both", "<b><i>", "</i></b>"), ("bold", "<b>", "</b>"), ("italic", "<i>", "</i>"),
        ("underline", "<u>", "</u>"), ("strike", "<s>", "</s>")
    ];

    private static string FillEncoded(string html, Func<string, string> fill) =>
        Placeholder().Replace(html, m => WebUtility.HtmlEncode(fill(m.Value)));

    // A mark must touch the text it formats, so "5 * 3 * 2" is left alone.
    [GeneratedRegex(
        @"\*\*\*(?=[^\s*])(?<both>.+?)(?<=[^\s*])\*\*\*(?!\*)" +
        @"|\*\*(?=\S)(?<bold>.+?)(?<=\S)\*\*(?!\*)" +
        @"|\*(?=[^\s*])(?<italic>.+?)(?<=[^\s*])\*(?!\*)" +
        @"|__(?=[^\s_])(?<underline>.+?)(?<=[^\s_])__(?!_)" +
        @"|~~(?=[^\s~])(?<strike>.+?)(?<=[^\s~])~~(?!~)")]
    private static partial Regex Marks();

    [GeneratedRegex(@"^(?:-|(?<number>[0-9]{1,2})\.)[ \t]+(?=\S)")]
    private static partial Regex ListMark();

    [GeneratedRegex(@"\{[^{}\r\n]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex BlankLines();
}
