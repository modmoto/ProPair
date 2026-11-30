using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ProPair.Domain.Rules;

namespace ProPair.Adapters.NewRecruit.Acl;

/// <summary>
/// The texts of the army books carry some HTML. It becomes plain runs of text, so nothing foreign is ever rendered
/// as markup: bold, italic and line breaks survive, table cells are separated by a dot, every other tag is dropped.
/// </summary>
public static partial class RuleMarkup
{
    public static IReadOnlyList<TextRun> Parse(string markup)
    {
        // without any <br> the line breaks of the text are the only ones, otherwise they are source formatting
        if (!markup.Contains("<br", StringComparison.OrdinalIgnoreCase) && !markup.Contains("<table", StringComparison.OrdinalIgnoreCase))
            markup = markup.Trim().Replace("\n", "<br>");

        var runs = new Runs();
        int bold = 0, italic = 0, cell = 0;
        foreach (Match token in Token().Matches(markup))
        {
            if (token.Groups["tag"] is not { Success: true } tag)
            {
                var text = Whitespace().Replace(WebUtility.HtmlDecode(token.Value), " ").Replace("--", "–");
                runs.Add(text, bold > 0, italic > 0);
                continue;
            }

            var closing = token.Groups["close"].Value.Length > 0;
            var step = closing ? -1 : 1;
            switch (tag.Value.ToLowerInvariant())
            {
                case "b": bold = Math.Max(0, bold + step); break;
                case "i": italic = Math.Max(0, italic + step); break;
                case "h5":
                    runs.Break();
                    bold = Math.Max(0, bold + step);
                    break;
                case "br" or "hr": runs.Break(); break;
                case "table": runs.Break(); break;
                case "tr" when !closing:
                    runs.Break();
                    cell = 0;
                    break;
                case "td" or "th" when !closing:
                    if (cell++ > 0) runs.Add(" · ", false, false);
                    break;
            }
        }

        return runs.ToList();
    }

    private sealed class Runs
    {
        private readonly List<TextRun> _runs = [];
        private readonly StringBuilder _text = new();
        private (bool Bold, bool Italic) _style;

        public void Add(string text, bool bold, bool italic)
        {
            if (AtLineStart) text = text.TrimStart();
            if (text.Length == 0) return;
            if (_style != (bold, italic)) Flush();
            _style = (bold, italic);
            _text.Append(text);
        }

        /// <summary>At most one empty line, none at the start.</summary>
        public void Break()
        {
            Flush();
            if (_runs.Count == 0 || _runs is [.., { Text: "\n" }, { Text: "\n" }]) return;
            if (_runs[^1].Text.EndsWith(' ')) _runs[^1] = _runs[^1] with { Text = _runs[^1].Text.TrimEnd() };
            _runs.Add(new TextRun("\n"));
        }

        public List<TextRun> ToList()
        {
            Flush();
            while (_runs.Count > 0 && string.IsNullOrWhiteSpace(_runs[^1].Text)) _runs.RemoveAt(_runs.Count - 1);
            if (_runs.Count > 0) _runs[^1] = _runs[^1] with { Text = _runs[^1].Text.TrimEnd() };
            return _runs;
        }

        private bool AtLineStart => _text.Length == 0 && (_runs.Count == 0 || _runs[^1].Text == "\n");

        private void Flush()
        {
            if (_text.Length == 0) return;
            _runs.Add(new TextRun(_text.ToString(), _style.Bold, _style.Italic));
            _text.Clear();
        }
    }

    /// <summary>A tag, or the text up to the next one (a "&lt;" that starts no tag is text).</summary>
    [GeneratedRegex(@"<(?<close>/?)(?<tag>[a-zA-Z][a-zA-Z0-9]*)[^<>]*>|<|[^<]+")]
    private static partial Regex Token();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
