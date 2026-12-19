namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>
/// The lexical scanner of the TypeScript parser (spec §5.3): text in, tokens out, no tree and no recursion over the source. Comments
/// are dropped. A string that is not closed ends at its line, so JSX text with an apostrophe cannot swallow the file. A template
/// literal is one token. A '/' is a regex only where an expression can start.
/// </summary>
internal sealed partial class TsScanner(string text, CancellationToken cancellationToken)
{
    private static readonly string[] _operators =
    [
        "...", "===", "!==", "**=", "<<=", "&&=", "||=", "??=", "=>", "==", "!=", "<=", ">=", "&&", "||", "??", "?.", "++", "--",
        "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<", "**",
    ];

    private static readonly HashSet<string> _regexAfterWords = ["return", "typeof", "case", "do", "else", "in", "of", "void", "delete", "throw", "new", "yield", "await"];

    private static readonly HashSet<string> _regexAfterPunct = ["(", ",", "=", ":", "[", "!", "&", "|", "?", "{", "}", ";", "+", "-", "*", "%", "~", "^", "&&", "||", "??", "=>", "==", "===", "!=", "!==", "+=", "-=", "*=", "/="];

    private readonly List<TsToken> _tokens = [];
    private int _i;
    private int _steps;
    private int _countedTo;
    private int _line = 1;

    /// <summary>Scans the whole text.</summary>
    /// <returns>The tokens in source order.</returns>
    public List<TsToken> Run()
    {
        while (_i < text.Length)
        {
            if ((++_steps & 0x3FF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (!SkipTrivia())
            {
                ReadToken();
            }
        }

        return _tokens;
    }

    private void ReadToken()
    {
        var start = _i;
        Add(ReadKind(text[_i]), start);
    }

    private TsTokenKind ReadKind(char c)
    {
        if (c is '"' or '\'')
        {
            ReadQuoted(c);
            return TsTokenKind.String;
        }

        if (c == '`')
        {
            SkipTemplate(0);
            return TsTokenKind.Template;
        }

        if (IsNumberStart(c))
        {
            ReadWhile(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_');
            return TsTokenKind.Number;
        }

        if (IsNameStart(c))
        {
            _i++;
            ReadWhile(IsWordPart);
            return TsTokenKind.Word;
        }

        if (c == '/' && RegexAllowed() && TryReadRegex())
        {
            return TsTokenKind.Regex;
        }

        ReadPunct();
        return TsTokenKind.Punct;
    }

    private bool IsNumberStart(char c) => char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Peek(1)));

    private bool IsNameStart(char c) => IsWordStart(c) || (c == '#' && IsWordStart(Peek(1)));

    private void ReadPunct()
    {
        foreach (var op in _operators)
        {
            if (string.CompareOrdinal(text, _i, op, 0, op.Length) == 0 && !(op == "?." && char.IsAsciiDigit(Peek(2))))
            {
                _i += op.Length;
                return;
            }
        }

        _i++;
    }

    private bool SkipTrivia()
    {
        var c = text[_i];
        if (char.IsWhiteSpace(c))
        {
            _i++;
            return true;
        }

        if (c == '/' && Peek(1) == '/')
        {
            while (_i < text.Length && text[_i] != '\n')
            {
                _i++;
            }

            return true;
        }

        if (c == '/' && Peek(1) == '*')
        {
            var close = text.IndexOf("*/", _i + 2, StringComparison.Ordinal);
            _i = close < 0 ? text.Length : close + 2;
            return true;
        }

        return false;
    }

    private bool RegexAllowed()
    {
        if (_tokens.Count == 0)
        {
            return true;
        }

        var previous = _tokens[^1];
        if (previous.Kind == TsTokenKind.Punct)
        {
            return _regexAfterPunct.Contains(previous.Text);
        }

        return previous.Kind == TsTokenKind.Word && _regexAfterWords.Contains(previous.Text);
    }

    private void Add(TsTokenKind kind, int start)
    {
        var line = LineAt(start);
        var endLine = LineAt(Math.Max(_i - 1, start));
        _tokens.Add(new TsToken(kind, text[start.._i], start, _i, line, endLine));
    }

    // Offsets only grow, so the count of line breaks carries from one call to the next.
    private int LineAt(int position)
    {
        while (_countedTo < position)
        {
            if (text[_countedTo++] == '\n')
            {
                _line++;
            }
        }

        return _line;
    }

    private char Peek(int ahead) => _i + ahead < text.Length ? text[_i + ahead] : '\0';

    private void ReadWhile(Func<char, bool> accept)
    {
        while (_i < text.Length && accept(text[_i]))
        {
            _i++;
        }
    }

    private static bool IsWordStart(char c) => char.IsLetter(c) || c is '_' or '$';

    private static bool IsWordPart(char c) => char.IsLetterOrDigit(c) || c is '_' or '$';
}
