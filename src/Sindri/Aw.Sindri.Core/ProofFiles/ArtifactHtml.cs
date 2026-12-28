using System.Globalization;
using System.Text;

namespace Aw.Sindri.Core.ProofFiles;

/// <summary>
/// Rewrites HTML from an allowlist. It reads tags itself and writes every tag and attribute it keeps from scratch, so nothing the source spelled
/// (case, line breaks, entities, a tag cut in two) reaches the output. A link, a form, a frame, a style and a script never survive.
/// </summary>
internal sealed class ArtifactHtml(string html)
{
    private static readonly HashSet<string> _tags = new(StringComparer.Ordinal)
    {
        "html", "body", "p", "div", "span", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li", "table", "thead", "tbody", "tfoot", "tr", "td", "th", "caption",
        "pre", "code", "em", "strong", "b", "i", "u", "br", "hr", "blockquote", "small", "sub", "sup", "figure", "figcaption", "details", "summary", "img",
    };

    // why: the content of these goes with the tag, as a browser treats it as raw text or never shows it
    private static readonly HashSet<string> _dropWithContent = new(StringComparer.Ordinal)
    {
        "script", "style", "iframe", "object", "noscript", "textarea", "title", "xmp", "template", "noembed", "noframes", "plaintext", "head",
    };

    private static readonly HashSet<string> _attributes = new(StringComparer.Ordinal) { "title", "alt", "colspan", "rowspan", "align", "width", "height", "lang", "dir" };

    private readonly StringBuilder _out = new(html.Length);
    private int _at;

    /// <summary>The cleaned HTML text.</summary>
    /// <param name="html">The HTML source.</param>
    internal static string Clean(string html) => new ArtifactHtml(html).Run();

    private bool More => _at < html.Length;

    private string Run()
    {
        while (More)
        {
            if (html[_at] == '<')
            {
                Tag();
            }
            else
            {
                _ = _out.Append(html[_at++]);
            }
        }

        return _out.ToString();
    }

    private void Tag()
    {
        var start = _at;
        if (string.CompareOrdinal(html, start, "<!--", 0, 4) == 0)
        {
            var close = html.IndexOf("-->", start + 4, StringComparison.Ordinal);
            _at = close < 0 ? html.Length : close + 3;
            return;
        }

        var next = start + 1 < html.Length ? html[start + 1] : '\0';
        if (next is '!' or '?')
        {
            SkipPast('>');
            return;
        }

        var end = next == '/';
        _at = start + (end ? 2 : 1);
        if (!More || !char.IsAsciiLetter(html[_at]))
        {
            _ = _out.Append("&lt;");
            _at = start + 1;
            return;
        }

        var name = Lower(ReadWhile(static c => !char.IsWhiteSpace(c) && c is not ('/' or '>' or '<')));
        Decide(name, end);
    }

    private void Decide(string name, bool end)
    {
        var attributes = new List<(string Name, string Value)>();
        if (end)
        {
            SkipPast('>');
        }
        else
        {
            Attributes(attributes);
        }

        if (_dropWithContent.Contains(name))
        {
            if (!end)
            {
                SkipContent(name);
            }

            return;
        }

        if (_tags.Contains(name))
        {
            Emit(name, end, attributes);
        }
    }

    private void SkipPast(char stop)
    {
        var close = html.IndexOf(stop, _at);
        _at = close < 0 ? html.Length : close + 1;
    }

    private void SkipContent(string name)
    {
        var close = html.IndexOf("</" + name, _at, StringComparison.OrdinalIgnoreCase);
        if (close < 0)
        {
            _at = html.Length;
            return;
        }

        _at = close;
        SkipPast('>');
    }

    private void Attributes(List<(string Name, string Value)> into)
    {
        while (More)
        {
            _ = ReadWhile(static c => char.IsWhiteSpace(c) || c == '/');
            if (!More)
            {
                return;
            }

            if (html[_at] == '>')
            {
                _at++;
                return;
            }

            if (html[_at] == '<')
            {
                return;
            }

            into.Add(Attribute());
        }
    }

    private (string Name, string Value) Attribute()
    {
        var first = html[_at++];
        var name = Lower(first + ReadWhile(static c => !char.IsWhiteSpace(c) && c is not ('=' or '>' or '/' or '<')));
        var save = _at;
        _ = ReadWhile(char.IsWhiteSpace);
        if (!More || html[_at] != '=')
        {
            _at = save;
            return (name, "");
        }

        _at++;
        _ = ReadWhile(char.IsWhiteSpace);
        return (name, Decode(Value()));
    }

    private string Value()
    {
        if (More && html[_at] is '"' or '\'')
        {
            var quote = html[_at++];
            var close = html.IndexOf(quote, _at);
            var value = close < 0 ? html[_at..] : html[_at..close];
            _at = close < 0 ? html.Length : close + 1;
            return value;
        }

        return ReadWhile(static c => !char.IsWhiteSpace(c) && c is not ('>' or '<'));
    }

    private string ReadWhile(Func<char, bool> take)
    {
        var from = _at;
        while (More && take(html[_at]))
        {
            _at++;
        }

        return html[from.._at];
    }

    private void Emit(string name, bool end, List<(string Name, string Value)> attributes)
    {
        _ = _out.Append('<');
        if (end)
        {
            _ = _out.Append('/').Append(name).Append('>');
            return;
        }

        _ = _out.Append(name);
        foreach (var (attribute, value) in attributes)
        {
            if (Kept(name, attribute, value) is { } shown)
            {
                _ = _out.Append(' ').Append(attribute).Append("=\"").Append(Escape(shown)).Append('"');
            }
        }

        _ = _out.Append('>');
    }

    private static string? Kept(string tag, string attribute, string value)
    {
        if (_attributes.Contains(attribute))
        {
            return value;
        }

        var image = attribute == "src" && tag == "img" && ArtifactCss.SafeTarget(value) && !value.TrimStart().StartsWith('#');
        return image ? ArtifactCss.Strip(value) : null;
    }

    private static string Lower(string text) => text.ToUpperInvariant().ToLowerInvariant();

    private static string Escape(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    // why: only numeric references and the five named ones are decoded; any other entity stays as text and is escaped again on output, so a miss can only drop a value
    private static string Decode(string value)
    {
        if (!value.Contains('&', StringComparison.Ordinal))
        {
            return value;
        }

        var sb = new StringBuilder(value.Length);
        var i = 0;
        while (i < value.Length)
        {
            if (value[i] == '&' && Reference(value, i) is { } found)
            {
                _ = sb.Append(found.Text);
                i = found.End;
            }
            else
            {
                _ = sb.Append(value[i++]);
            }
        }

        return sb.ToString();
    }

    private static (string Text, int End)? Reference(string value, int start)
    {
        var semicolon = value.IndexOf(';', start);
        if (semicolon < 0 || semicolon - start > 10)
        {
            return null;
        }

        var body = value[(start + 1)..semicolon];
        var decoded = body switch
        {
            "amp" => "&",
            "lt" => "<",
            "gt" => ">",
            "quot" => "\"",
            "apos" => "'",
            _ => Numeric(body),
        };
        return decoded is null ? null : (decoded, semicolon + 1);
    }

    private static string? Numeric(string body)
    {
        var hex = body.StartsWith("#x", StringComparison.OrdinalIgnoreCase);
        if (!hex && !body.StartsWith('#'))
        {
            return null;
        }

        var ok = int.TryParse(body.AsSpan(hex ? 2 : 1), hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var code);
        return ok && code is > 0 and <= 0x10FFFF && (code is < 0xD800 or > 0xDFFF) ? char.ConvertFromUtf32(code) : null;
    }
}
