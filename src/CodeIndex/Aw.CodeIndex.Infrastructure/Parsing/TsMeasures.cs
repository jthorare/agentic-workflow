using System.Security.Cryptography;
using System.Text;
using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>Measures a declaration by its tokens: the normalized token list and its hash, the complexity and the call sites. Iterative, no tree.</summary>
internal static class TsMeasures
{
    private static readonly HashSet<string> _keywords = new(StringComparer.Ordinal)
    {
        "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do", "else", "enum", "export", "extends", "finally", "for",
        "function", "if", "import", "in", "instanceof", "new", "return", "super", "switch", "this", "throw", "try", "typeof", "var", "void", "while", "with",
        "yield", "let", "static", "async", "await", "as", "satisfies", "public", "private", "protected", "readonly", "abstract", "interface", "implements", "keyof",
    };

    private static readonly HashSet<string> _literalWords = new(StringComparer.Ordinal) { "true", "false", "null", "undefined" };

    private static readonly HashSet<string> _decisionWords = new(StringComparer.Ordinal) { "if", "for", "while", "case", "catch" };

    private static readonly HashSet<string> _optionalMarks = new(StringComparer.Ordinal) { ":", ")", ",", "=" };

    private static readonly HashSet<string> _decisionPuncts = new(StringComparer.Ordinal) { "&&", "||", "??", "&&=", "||=", "??=" };

    /// <summary>Measures a declaration.</summary>
    /// <param name="code">The file.</param>
    /// <param name="declaration">The declaration.</param>
    /// <returns>The shape hash over the tokens from the first after 'export', the complexity, and the tokens of a callable symbol.</returns>
    public static SyntaxMeasure Measure(TsCode code, TsDecl declaration)
    {
        var tokens = new List<string>();
        var decisions = 0;
        for (var i = declaration.Core; i <= declaration.End; i++)
        {
            tokens.Add(Normalized(code[i]));
            decisions += IsDecision(code, i) ? 1 : 0;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', tokens)));
        var shape = Convert.ToHexStringLower(hash.AsSpan(0, 8));
        return new SyntaxMeasure(shape, declaration.Callable ? decisions + 1 : 0, declaration.Callable ? tokens : []);
    }

    /// <summary>The calls of a declaration by shape alone: 'name(', 'x.name(' and 'new Name('.</summary>
    /// <param name="code">The file.</param>
    /// <param name="declaration">The declaration.</param>
    /// <returns>The call sites in source order; none for a class (its base types come back as inheritance sites).</returns>
    public static IEnumerable<CallSite> CallSites(TsCode code, TsDecl declaration)
    {
        if (!declaration.Callable)
        {
            return Inherits(code, declaration);
        }

        var sites = new List<CallSite>();
        for (var i = declaration.ParamsOpen >= 0 ? declaration.ParamsOpen : declaration.Core; i <= declaration.End; i++)
        {
            if (IsCall(code, i, declaration.End))
            {
                sites.Add(Site(code, i));
            }
        }

        return sites;
    }

    // A word before '(' that is no keyword and no declared name ('function deep(').
    private static bool IsCall(TsCode code, int i, int end)
        => code.IsWord(i) && !_keywords.Contains(code[i].Text) && code.Punct(i + 1, "(") && code.Close(i + 1) <= end + 1 && !code.Word(i - 1, "function");

    private static IEnumerable<CallSite> Inherits(TsCode code, TsDecl declaration)
        => declaration.Bases.Select(b => new CallSite(EdgeKind.Inherits, code[b].Text, Arity: 0, "type:" + code[b].Text, code[b].Line));

    private static CallSite Site(TsCode code, int i)
    {
        var name = code[i].Text;
        var receiver = code.Word(i - 1, "new")
            ? "type:" + name
            : code.Punct(i - 1, ".") || code.Punct(i - 1, "?.") ? ReceiverOf(code, i - 2) : "this";
        var close = code.Close(i + 1);
        return new CallSite(EdgeKind.Calls, name, Arguments(code, i + 1, close), receiver, code[i].Line);
    }

    private static string ReceiverOf(TsCode code, int i)
    {
        if (code.Word(i, "this"))
        {
            return "this";
        }

        return code.IsWord(i) && !code.Punct(i - 1, ".") && char.IsUpper(code[i].Text[0]) ? "type:" + code[i].Text : "other";
    }

    private static int Arguments(TsCode code, int open, int close)
    {
        if (close <= open + 1 || close > code.Count)
        {
            return 0;
        }

        var count = 1;
        for (var k = open + 1; k < close; k++)
        {
            if (code.IsOpen(k))
            {
                k = code.Close(k);
            }
            else if (code.Punct(k, ",") && k < close - 1)
            {
                count++;
            }
        }

        return count;
    }

    private static string Normalized(TsToken token)
    {
        if (token.Kind == TsTokenKind.Punct)
        {
            return token.Text;
        }

        return token.Kind == TsTokenKind.Word && !_literalWords.Contains(token.Text) ? (_keywords.Contains(token.Text) ? token.Text : "id") : "lit";
    }

    // A decision word or short-circuit operator; a '?' is a ternary unless an optional marker ('a?: T', 'a?)', 'a?,') follows it.
    private static bool IsDecision(TsCode code, int i)
    {
        var token = code[i];
        if (token.Kind == TsTokenKind.Word)
        {
            return _decisionWords.Contains(token.Text);
        }

        return token.Kind == TsTokenKind.Punct && (_decisionPuncts.Contains(token.Text) || (token.Text == "?" && !_optionalMarks.Contains(code.TextOf(i + 1))));
    }
}
