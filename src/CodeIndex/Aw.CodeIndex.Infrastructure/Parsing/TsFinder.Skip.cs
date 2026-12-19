namespace Aw.CodeIndex.Infrastructure.Parsing;

// Moving over things without reading them: types, generics, expressions, whole statements.
internal sealed partial class TsFinder
{
    // Words after which a line break does not end the statement.
    private static readonly HashSet<string> _openWords = ["typeof", "new", "await", "instanceof", "in", "extends", "keyof", "as", "satisfies", "void", "delete", "return", "throw"];

    private static readonly HashSet<string> _continuingWords = ["else", "catch", "finally", "instanceof", "in", "as", "satisfies", "extends"];

    private static readonly HashSet<string> _continuing =
    [
        ".", "?.", "?", ":", "&&", "||", "??", "+", "-", "*", "/", "%", "|", "&", "=", "==", "===", "!=", "!==", "<", ">", "<=", ">=", "=>", ",", ")", "]", "}",
        "**", "^", "<<", "+=", "-=", "*=", "/=", "&&=", "||=", "??=",
    ];

    // A '<' that finds no '>' within this many tokens is a comparison, not a generic list: the scan stays linear on hostile text.
    private const int MaxAngleScan = 512;

    private static readonly HashSet<string> _stops = [";"];

    private static readonly HashSet<string> _valueEnds = [")", "]", "}", "++", "--"];

    private static readonly HashSet<string> _typeJoiners = [":", "|", "&", "<", ",", "=>", "extends", "keyof", "typeof", "is", "(", "[", "=", "?"];

    // The index after the '>' that closes the '<' at open; open + 1 when the '<' is no generic list.
    private int SkipAngles(int open)
    {
        var depth = 0;
        for (var k = open; k < Math.Min(code.Count, open + MaxAngleScan); k++)
        {
            if (code[k].Kind != TsTokenKind.Punct)
            {
                continue;
            }

            if (code.IsOpen(k))
            {
                k = code.Close(k);
                continue;
            }

            var text = code[k].Text;
            if (string.Equals(text, "<", StringComparison.Ordinal))
            {
                depth++;
            }
            else if (string.Equals(text, ">", StringComparison.Ordinal) && --depth == 0)
            {
                return k + 1;
            }
            else if (string.Equals(text, ";", StringComparison.Ordinal) || TsPunctuation.Closes(text))
            {
                return open + 1;
            }
        }

        return open + 1;
    }

    private int SkipGenerics(int i) => code.Punct(i, "<") ? SkipAngles(i) : i;

    // The end (exclusive) of an expression, a type or a statement that starts at from: the next ';', a ',' when asked, an
    // unmatched closing bracket, or a line break between two tokens that cannot continue each other.
    private int ExpressionEnd(int from, int to, bool stopAtComma, bool typeMode)
    {
        var k = from;
        while (k < to)
        {
            var next = Step(k, stopAtComma, typeMode);
            if (next < 0)
            {
                return k;
            }

            k = next;
            if (k < to && k > from && code[k].Line > code[k - 1].EndLine && EndsValue(code[k - 1]) && !Continues(code[k]))
            {
                return k;
            }
        }

        return Math.Min(k, to);
    }

    private int Step(int k, bool stopAtComma, bool typeMode)
    {
        var token = code[k];
        if (token.Kind != TsTokenKind.Punct)
        {
            return k + 1;
        }

        if (code.IsOpen(k))
        {
            return code.Close(k) + 1;
        }

        if (StopsAt(token.Text, stopAtComma, typeMode))
        {
            return -1;
        }

        return typeMode && token.Text == "<" ? SkipAngles(k) : k + 1;
    }

    private static bool StopsAt(string text, bool stopAtComma, bool typeMode)
        => _stops.Contains(text) || TsPunctuation.Closes(text) || (stopAtComma && text == ",") || (typeMode && text == "=");

    private static bool EndsValue(TsToken previous) => previous.Kind == TsTokenKind.Punct
        ? _valueEnds.Contains(previous.Text)
        : previous.Kind != TsTokenKind.Word || !_openWords.Contains(previous.Text);

    private static bool Continues(TsToken next) => next.Kind == TsTokenKind.Punct ? _continuing.Contains(next.Text) : next.Kind == TsTokenKind.Word && _continuingWords.Contains(next.Text);

    // The end (exclusive) of a statement nobody reads, with its ';' taken; always past start.
    private int SkipStatement(int start, int to)
    {
        var end = ExpressionEnd(start, to, stopAtComma: false, typeMode: false);
        return Math.Max(code.Punct(end, ";") ? end + 1 : end, start + 1);
    }

    // The '{' of a body at or after j, or -1 when a ';' comes first (a signature without a body). A '{' right after ':', '|', '&' and the like is a type literal.
    private int FindBody(int j, int to)
    {
        for (var k = j; k < to; k++)
        {
            if (code.Punct(k, "{") && !(k > j && _typeJoiners.Contains(code.TextOf(k - 1))))
            {
                return k;
            }

            if (code.Punct(k, ";") || code.Punct(k, "}") || EndsSignature(k, j))
            {
                return -1;
            }

            if (code.Punct(k, "<"))
            {
                k = SkipAngles(k) - 1;
            }
            else if (code.IsOpen(k))
            {
                k = code.Close(k);
            }
        }

        return -1;
    }

    // A signature with no body ends at a line break that no operator continues ('abstract area(): number' then the next member).
    private bool EndsSignature(int k, int from)
        => k > from && !code.Punct(k, "{") && code[k].Line > code[k - 1].EndLine && EndsValue(code[k - 1]) && !Continues(code[k]);

    // The '=>' of an arrow whose '(...)' ends just before k, after an optional return type; -1 when there is none.
    private int FindArrow(int k, int to)
    {
        if (code.Punct(k, "=>"))
        {
            return k;
        }

        if (!code.Punct(k, ":"))
        {
            return -1;
        }

        for (var m = k + 1; m < to; m++)
        {
            if (code.Punct(m, "=>"))
            {
                return m;
            }

            if (code.Punct(m, ";") || code.Punct(m, "="))
            {
                return -1;
            }

            m = code.Punct(m, "<") ? SkipAngles(m) - 1 : code.IsOpen(m) ? code.Close(m) : m;
        }

        return -1;
    }
}
