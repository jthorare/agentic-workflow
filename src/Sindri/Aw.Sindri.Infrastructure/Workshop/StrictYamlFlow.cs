namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Parses inline YAML flow maps ({...}) and sequences ([...]), including multi-line flow collections.</summary>
internal sealed class StrictYamlFlow
{
    private const int MaxDepth = 64;

    private readonly IReadOnlyList<StrictYamlLine> _lines;
    private int _lineIndex;
    private int _col;

    private StrictYamlFlow(IReadOnlyList<StrictYamlLine> lines, int lineIndex, int col)
    {
        _lines = lines;
        _lineIndex = lineIndex;
        _col = col;
    }

    /// <summary>Parses a flow collection starting at <paramref name="col"/> on <paramref name="lineIndex"/>.</summary>
    internal static (StrictYamlNode? Node, int NextLineIndex, StrictYamlError? Error) Parse(IReadOnlyList<StrictYamlLine> lines, int lineIndex, int col, int depth)
    {
        var reader = new StrictYamlFlow(lines, lineIndex, col);
        var (node, error) = reader.ReadValue(depth);
        if (error is not null)
        {
            return (null, lineIndex, error);
        }

        var trailing = reader.CheckTrailing();
        return trailing is not null ? (null, lineIndex, trailing) : (node, reader._lineIndex + 1, null);
    }

    private StrictYamlLine Current => _lines[_lineIndex];

    private StrictYamlError? CheckTrailing()
    {
        var rest = Current.Content[_col..].TrimStart(' ');
        if (rest.Length == 0 || rest[0] == '#')
        {
            return null;
        }

        return rest.Contains('\t', StringComparison.Ordinal)
            ? new StrictYamlError(Current.Number, "tabs are not allowed")
            : new StrictYamlError(Current.Number, "unexpected text after inline collection");
    }

    private StrictYamlError? SkipSpace()
    {
        while (_lineIndex < _lines.Count)
        {
            var text = Current.Content;
            while (_col < text.Length && text[_col] == ' ')
            {
                _col++;
            }

            if (_col < text.Length && text[_col] == '\t')
            {
                return new StrictYamlError(Current.Number, "tabs are not allowed");
            }

            if (_col < text.Length && text[_col] != '#')
            {
                return null;
            }

            _lineIndex++;
            _col = 0;
        }

        return null;
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ReadValue(int depth)
    {
        if (depth > MaxDepth)
        {
            return (null, new StrictYamlError(Current.Number, "YAML nesting is too deep"));
        }

        if (SkipSpace() is { } err)
        {
            return (null, err);
        }

        if (_lineIndex >= _lines.Count)
        {
            return (null, new StrictYamlError(_lines[^1].Number, "unexpected end of inline collection"));
        }

        var ch = Current.Content[_col];
        return ch switch
        {
            '{' => ReadMap(depth + 1),
            '[' => ReadList(depth + 1),
            '"' or '\'' => ReadQuotedNode(),
            _ => ReadPlainScalar(),
        };
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ReadMap(int depth)
    {
        var startLine = Current.Number;
        _col++;
        var fields = new List<KeyValuePair<string, StrictYamlNode>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            if (SkipSpace() is { } err)
            {
                return (null, err);
            }

            if (_lineIndex >= _lines.Count)
            {
                return (null, new StrictYamlError(startLine, "unterminated '{' map"));
            }

            if (Current.Content[_col] == '}')
            {
                _col++;
                return (StrictYamlNode.Map(fields, startLine), null);
            }

            var (entry, entryErr) = ReadMapEntry(depth, seen);
            if (entryErr is not null)
            {
                return (null, entryErr);
            }

            fields.Add(entry);
            if (ReadSeparator('}', startLine) is { } sepErr)
            {
                return (null, sepErr);
            }
        }
    }

    private (KeyValuePair<string, StrictYamlNode> Entry, StrictYamlError? Error) ReadMapEntry(int depth, HashSet<string> seen)
    {
        var keyLine = Current.Number;
        var (key, keyErr) = ReadKey();
        if (keyErr is not null)
        {
            return (default, keyErr);
        }

        if (!seen.Add(key!)) // why: keyErr is null so key is non-null
        {
            return (default, new StrictYamlError(keyLine, $"duplicate key '{key}'"));
        }

        if (SkipSpace() is { } spaceErr)
        {
            return (default, spaceErr);
        }

        if (_lineIndex >= _lines.Count || Current.Content[_col] != ':')
        {
            return (default, new StrictYamlError(keyLine, $"expected ':' after key '{key}'"));
        }

        _col++;
        var (value, valErr) = ReadValue(depth);
        return valErr is not null ? (default, valErr) : (KeyValuePair.Create(key!, value!), null); // why: keyErr and valErr are null
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ReadList(int depth)
    {
        var startLine = Current.Number;
        _col++;
        var items = new List<StrictYamlNode>();
        while (true)
        {
            if (SkipSpace() is { } err)
            {
                return (null, err);
            }

            if (_lineIndex >= _lines.Count)
            {
                return (null, new StrictYamlError(startLine, "unterminated '[' sequence"));
            }

            if (Current.Content[_col] == ']')
            {
                _col++;
                return (StrictYamlNode.List(items, startLine), null);
            }

            var (item, itemErr) = ReadValue(depth);
            if (itemErr is not null)
            {
                return (null, itemErr);
            }

            items.Add(item!); // why: itemErr is null
            if (ReadSeparator(']', startLine) is { } sepErr)
            {
                return (null, sepErr);
            }
        }
    }

    private StrictYamlError? ReadSeparator(char closing, int startLine)
    {
        if (SkipSpace() is { } err)
        {
            return err;
        }

        if (_lineIndex >= _lines.Count)
        {
            return new StrictYamlError(startLine, $"unterminated inline collection, expected '{closing}'");
        }

        var ch = Current.Content[_col];
        if (ch == ',')
        {
            _col++;
            return null;
        }

        return ch == closing ? null : new StrictYamlError(Current.Number, $"expected ',' or '{closing}'");
    }

    private (string? Key, StrictYamlError? Error) ReadKey()
    {
        var text = Current.Content;
        if (text[_col] is '"' or '\'')
        {
            var (quoted, next, err) = StrictYamlScalar.ReadQuoted(text, _col, Current.Number);
            _col = next;
            return (quoted, err);
        }

        var start = _col;
        while (_col < text.Length && !IsKeyEnd(text, _col))
        {
            if (text[_col] == '\t')
            {
                return (null, new StrictYamlError(Current.Number, "tabs are not allowed"));
            }

            _col++;
        }

        var raw = text[start.._col].TrimEnd(' ');
        return raw.Length == 0
            ? (null, new StrictYamlError(Current.Number, "mapping key is empty"))
            : StrictYamlScalar.RefusedPrefix(raw, Current.Number) is { } refused
                ? (null, refused)
                : (raw, null);
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ReadQuotedNode()
    {
        var line = Current.Number;
        var (value, next, err) = StrictYamlScalar.ReadQuoted(Current.Content, _col, line);
        _col = next;
        return err is not null ? (null, err) : (StrictYamlNode.Scalar(value!, line), null); // why: err is null
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ReadPlainScalar()
    {
        var text = Current.Content;
        var line = Current.Number;
        var start = _col;
        while (_col < text.Length && !IsPlainEnd(text, _col))
        {
            if (text[_col] == '\t')
            {
                return (null, new StrictYamlError(line, "tabs are not allowed"));
            }

            _col++;
        }

        var raw = text[start.._col].TrimEnd(' ');
        if (StrictYamlScalar.RefusedPrefix(raw, line) is { } refused)
        {
            return (null, refused);
        }

        return (StrictYamlNode.Scalar(raw, line), null);
    }

    private static bool IsKeyEnd(string text, int i) => text[i] is ':' or ',' or '}' or ']';

    private static bool IsPlainEnd(string text, int i) =>
        text[i] is ',' or '}' or ']' || (text[i] == '#' && i > 0 && text[i - 1] == ' ');
}
