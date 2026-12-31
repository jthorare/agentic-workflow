namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// ARCH-CONTRACTS-001: every Features/**/*Contracts.cs (and *.Features/**/*Contracts.cs) file declares only
/// record, record struct, or enum DTO types — zero classes, services, handlers, interfaces, delegates, or non-record structs.
/// </summary>
public static class ContractsFileRules
{
    /// <summary>Rule id.</summary>
    public const string Id = "ARCH-CONTRACTS-001";

    private const string Fix =
        "keep only record, record struct, or enum DTO declarations in *Contracts.cs; move classes, services, handlers, interfaces, delegates, or non-record structs into their own files";

    private static readonly HashSet<string> _forbiddenKinds = new(StringComparer.Ordinal)
    {
        "class",
        "struct",
        "interface",
        "delegate",
    };

    private static readonly HashSet<string> _modifiers = new(StringComparer.Ordinal)
    {
        "public",
        "internal",
        "private",
        "protected",
        "file",
        "sealed",
        "abstract",
        "static",
        "partial",
        "readonly",
        "ref",
        "unsafe",
        "new",
        "required",
    };

    /// <summary>Whether a repo-relative path is a Features *Contracts.cs file subject to ARCH-CONTRACTS-001.</summary>
    /// <param name="relativePath">Repo-relative path using forward or back slashes.</param>
    /// <returns>True when the path lives under a Features folder or *.Features project and ends with Contracts.cs.</returns>
    public static bool IsContractsFile(string relativePath)
    {
        var norm = relativePath.Replace('\\', '/');
        if (!norm.EndsWith("Contracts.cs", StringComparison.Ordinal)
            || norm.Contains("/bin/", StringComparison.Ordinal)
            || norm.Contains("/obj/", StringComparison.Ordinal))
        {
            return false;
        }

        var segments = norm.Split('/');
        return segments[..^1].Any(IsFeaturesSegment);
    }

    /// <summary>Checks every matching *Contracts.cs file under <paramref name="srcRoot"/>.</summary>
    /// <param name="srcRoot">Absolute path to the repository's src/ directory.</param>
    /// <returns>Violations found across all matching *Contracts.cs files.</returns>
    public static IReadOnlyList<Violation> CheckDirectory(string srcRoot)
    {
        if (!Directory.Exists(srcRoot))
        {
            throw new DirectoryNotFoundException($"Source directory not found: {srcRoot}");
        }

        return [.. Directory.EnumerateFiles(srcRoot, "*Contracts.cs", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => (File: file, Rel: "src/" + Path.GetRelativePath(srcRoot, file).Replace('\\', '/')))
            .Where(item => IsContractsFile(item.Rel))
            .SelectMany(item => CheckSource(item.Rel, File.ReadAllText(item.File)))];
    }

    /// <summary>Checks one *Contracts.cs file's C# source text.</summary>
    /// <param name="path">File path used in diagnostic messages.</param>
    /// <param name="source">C# source text.</param>
    /// <returns>Violations for any non-record/non-enum type declaration.</returns>
    public static IReadOnlyList<Violation> CheckSource(string path, string source)
    {
        var tokens = Tokenize(source);
        var state = new ScanState();
        List<Violation> violations = [];

        for (var i = 0; i < tokens.Count; i++)
        {
            var tok = tokens[i];
            if (state.AdvanceDelimiter(tok))
            {
                continue;
            }

            if (IsForbiddenDeclaration(tokens, i))
            {
                violations.Add(BuildViolation(path, tokens, i));
            }
        }

        return violations;
    }

    private static bool IsFeaturesSegment(string segment) =>
        string.Equals(segment, "Features", StringComparison.Ordinal)
        || segment.EndsWith(".Features", StringComparison.Ordinal);

    private static readonly HashSet<string> _boundaryTokens = new(StringComparer.Ordinal)
    {
        "{",
        "}",
        ";",
        "]",
    };

    private static readonly HashSet<string> _resetTokens = new(StringComparer.Ordinal)
    {
        "{",
        "}",
        ";",
        "=>",
    };

    private static readonly HashSet<string> _constraintTokens = new(StringComparer.Ordinal)
    {
        "where",
        ":",
    };

    private static bool IsForbiddenDeclaration(List<string> tokens, int index)
    {
        var tok = tokens[index];
        if (!_forbiddenKinds.Contains(tok))
        {
            return false;
        }

        if (index > 0
            && string.Equals(tokens[index - 1], "record", StringComparison.Ordinal)
            && (string.Equals(tok, "class", StringComparison.Ordinal) || string.Equals(tok, "struct", StringComparison.Ordinal)))
        {
            return false;
        }

        return HasDeclarationPrefix(tokens, index);
    }

    private static Violation BuildViolation(string path, List<string> tokens, int index)
    {
        var kind = tokens[index];
        var nameOffset = string.Equals(kind, "delegate", StringComparison.Ordinal) ? 2 : 1;
        var name = index + nameOffset < tokens.Count ? tokens[index + nameOffset] : "<unknown>";
        return new Violation(
            Id,
            $"{path} declares '{kind} {name}'; *Contracts.cs files may declare only record, record struct, or enum DTOs",
            Fix);
    }

    private static bool HasDeclarationPrefix(List<string> tokens, int index)
    {
        var cursor = index - 1;
        while (cursor >= 0 && _modifiers.Contains(tokens[cursor]))
        {
            cursor--;
        }

        return cursor < 0 || _boundaryTokens.Contains(tokens[cursor]);
    }

    private static List<string> Tokenize(string source)
    {
        List<string> tokens = [];
        var i = 0;
        while (i < source.Length)
        {
            if (TrySkipTrivia(source, ref i) || TrySkipStringOrChar(source, ref i))
            {
                continue;
            }

            if (TryReadPunctuation(source, ref i, out var punct))
            {
                tokens.Add(punct);
                continue;
            }

            if (TryReadIdentifier(source, ref i, out var ident))
            {
                tokens.Add(ident);
                continue;
            }

            i++;
        }

        return tokens;
    }

    private static bool TrySkipTrivia(string source, ref int i)
    {
        var ch = source[i];
        if (char.IsWhiteSpace(ch))
        {
            i++;
            return true;
        }

        if (ch == '#')
        {
            i = SkipToNewline(source, i + 1);
            return true;
        }

        if (ch == '/' && i + 1 < source.Length && source[i + 1] == '/')
        {
            i = SkipToNewline(source, i + 2);
            return true;
        }

        if (ch == '/' && i + 1 < source.Length && source[i + 1] == '*')
        {
            var close = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
            i = close < 0 ? source.Length : close + 2;
            return true;
        }

        return false;
    }

    private static bool TryReadPunctuation(string source, ref int i, out string token)
    {
        var ch = source[i];
        if (ch == '=' && i + 1 < source.Length && source[i + 1] == '>')
        {
            token = "=>";
            i += 2;
            return true;
        }

        if (ch is '{' or '}' or '(' or ')' or '[' or ']' or ';' or ':')
        {
            token = ch.ToString();
            i++;
            return true;
        }

        token = string.Empty;
        return false;
    }

    private static bool TryReadIdentifier(string source, ref int i, out string token)
    {
        var ch = source[i];
        if (!char.IsLetter(ch) && ch != '_' && ch != '@')
        {
            token = string.Empty;
            return false;
        }

        var start = i++;
        while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_'))
        {
            i++;
        }

        token = source[start..i];
        return true;
    }

    private static int SkipToNewline(string source, int index)
    {
        var nl = source.IndexOf('\n', index);
        return nl < 0 ? source.Length : nl + 1;
    }

    private static bool TrySkipStringOrChar(string source, ref int i)
    {
        if (source[i] == '\'')
        {
            i = SkipQuoted(source, i + 1, '\'');
            return true;
        }

        var prefixStart = i;
        var (verbatim, interpolated) = ScanStringPrefix(source, ref i);
        if (i >= source.Length || source[i] != '"')
        {
            i = prefixStart;
            return false;
        }

        i = SkipStringBody(source, i, verbatim, interpolated);
        return true;
    }

    private static (bool Verbatim, bool Interpolated) ScanStringPrefix(string source, ref int i)
    {
        var verbatim = false;
        var interpolated = false;
        while (i < source.Length && source[i] is '$' or '@')
        {
            verbatim |= source[i] == '@';
            interpolated |= source[i] == '$';
            i++;
        }

        return (verbatim, interpolated);
    }

    private static int SkipStringBody(string source, int i, bool verbatim, bool interpolated)
    {
        var quotes = 0;
        while (i + quotes < source.Length && source[i + quotes] == '"')
        {
            quotes++;
        }

        if (!verbatim && quotes >= 3)
        {
            var closer = new string('"', quotes);
            var end = source.IndexOf(closer, i + quotes, StringComparison.Ordinal);
            return end < 0 ? source.Length : end + quotes;
        }

        if (!verbatim && quotes == 2)
        {
            return i + 2;
        }

        if (interpolated)
        {
            return SkipInterpolated(source, i + 1, verbatim);
        }

        return verbatim ? SkipVerbatim(source, i + 1) : SkipQuoted(source, i + 1, '"');
    }

    private static int SkipInterpolated(string source, int i, bool verbatim)
    {
        while (i < source.Length)
        {
            var ch = source[i];
            if (!verbatim && ch == '\\')
            {
                i += 2;
                continue;
            }

            if (ch == '"')
            {
                if (!verbatim || !HasNextChar(source, i, '"'))
                {
                    return i + 1;
                }

                i += 2;
                continue;
            }

            if (ch == '{')
            {
                i = HasNextChar(source, i, '{') ? i + 2 : SkipInterpolationHole(source, i + 1, verbatim);
                continue;
            }

            i++;
        }

        return source.Length;
    }

    private static bool HasNextChar(string source, int i, char expected) =>
        i + 1 < source.Length && source[i + 1] == expected;

    private static bool IsTopLevelFormatColon(char ch, int braces, int parens, int brackets) =>
        ch == ':' && braces == 1 && parens == 0 && brackets == 0;

    private static int SkipInterpolationHole(string source, int i, bool verbatim)
    {
        var braces = 1;
        var parens = 0;
        var brackets = 0;
        while (i < source.Length && braces > 0)
        {
            if (TrySkipTrivia(source, ref i) || TrySkipStringOrChar(source, ref i))
            {
                continue;
            }

            var ch = source[i];
            if (IsTopLevelFormatColon(ch, braces, parens, brackets))
            {
                return SkipFormatClause(source, i + 1, verbatim);
            }

            UpdateHoleNesting(ch, ref braces, ref parens, ref brackets);
            i++;
        }

        return i;
    }

    private static void UpdateHoleNesting(char ch, ref int braces, ref int parens, ref int brackets)
    {
        switch (ch)
        {
            case '{': braces++; break;
            case '}': braces--; break;
            case '(': parens++; break;
            case ')': parens = Math.Max(0, parens - 1); break;
            case '[': brackets++; break;
            case ']': brackets = Math.Max(0, brackets - 1); break;
            default: break;
        }
    }

    private static int SkipFormatClause(string source, int i, bool verbatim)
    {
        while (i < source.Length)
        {
            var ch = source[i];
            if (!verbatim && ch == '\\')
            {
                i += 2;
                continue;
            }

            if (verbatim && ch == '"' && HasNextChar(source, i, '"'))
            {
                i += 2;
                continue;
            }

            if (ch == '}')
            {
                return i + 1;
            }

            i++;
        }

        return source.Length;
    }

    private static int SkipQuoted(string source, int i, char quote)
    {
        while (i < source.Length)
        {
            if (source[i] == '\\')
            {
                i += 2;
                continue;
            }

            if (source[i] == quote)
            {
                return i + 1;
            }

            i++;
        }

        return source.Length;
    }

    private static int SkipVerbatim(string source, int i)
    {
        while (i < source.Length)
        {
            if (source[i] == '"')
            {
                if (i + 1 < source.Length && source[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return source.Length;
    }

    private sealed class ScanState
    {
        private int _parenDepth;
        private int _bracketDepth;
        private bool _inConstraintOrBase;

        public bool AdvanceDelimiter(string tok)
        {
            if (UpdateDepth(tok))
            {
                return true;
            }

            if (_parenDepth > 0 || _bracketDepth > 0)
            {
                return true;
            }

            if (_resetTokens.Contains(tok))
            {
                _inConstraintOrBase = false;
                return true;
            }

            if (_constraintTokens.Contains(tok))
            {
                _inConstraintOrBase = true;
                return true;
            }

            return _inConstraintOrBase;
        }

        private bool UpdateDepth(string tok)
        {
            if (string.Equals(tok, "(", StringComparison.Ordinal))
            {
                _parenDepth++;
                return true;
            }

            if (string.Equals(tok, ")", StringComparison.Ordinal))
            {
                _parenDepth = Math.Max(0, _parenDepth - 1);
                return true;
            }

            if (string.Equals(tok, "[", StringComparison.Ordinal))
            {
                _bracketDepth++;
                return true;
            }

            if (string.Equals(tok, "]", StringComparison.Ordinal))
            {
                _bracketDepth = Math.Max(0, _bracketDepth - 1);
                return true;
            }

            return false;
        }
    }
}
