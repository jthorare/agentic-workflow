namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// Strict YAML subset reader for process-compose files: maps, sequences, inline {..}/[..], quoted/unquoted scalars, and comments.
/// Refuses anchors (&amp;), aliases (*), tags (!), block scalars (|/&gt;), tabs, duplicate keys, and multi-document streams.
/// </summary>
internal sealed class StrictYamlReader
{
    private const int MaxDepth = 64;

    private readonly IReadOnlyList<StrictYamlLine> _lines;
    private int _pos;

    private StrictYamlReader(IReadOnlyList<StrictYamlLine> lines)
    {
        _lines = lines;
    }

    /// <summary>Parses a strict YAML document.</summary>
    internal static (StrictYamlNode? Node, StrictYamlError? Error) Parse(string text)
    {
        var (lines, prepErr) = PrepareLines(text);
        if (prepErr is not null)
        {
            return (null, prepErr);
        }

        if (lines.Count == 0)
        {
            return (StrictYamlNode.Map([], 1), null);
        }

        var reader = new StrictYamlReader(lines);
        var (root, err) = reader.ParseBlock(lines[0].Indent, 0);
        if (err is not null)
        {
            return (null, err);
        }

        return reader._pos < lines.Count
            ? (null, new StrictYamlError(lines[reader._pos].Number, "unexpected indentation"))
            : (root, null);
    }

    private static (List<StrictYamlLine> Lines, StrictYamlError? Error) PrepareLines(string text)
    {
        var result = new List<StrictYamlLine>();
        var rawLines = text.ReplaceLineEndings("\n").Split('\n');
        var sawEnd = false;
        for (var i = 0; i < rawLines.Length; i++)
        {
            var err = AddLine(rawLines[i], i + 1, result, ref sawEnd);
            if (err is not null)
            {
                return (result, err);
            }
        }

        return (result, null);
    }

    private static StrictYamlError? AddLine(string raw, int lineNumber, List<StrictYamlLine> result, ref bool sawEnd)
    {
        var (indent, tabErr) = SkipSpaces(raw, 0, lineNumber);
        if (tabErr is not null)
        {
            return tabErr;
        }

        var content = raw[indent..];
        if (content.Length == 0 || content[0] == '#')
        {
            return null;
        }

        if (indent == 0 && IsDocumentMarker(content))
        {
            return HandleMarker(content, lineNumber, result.Count > 0, ref sawEnd);
        }

        if (sawEnd)
        {
            return new StrictYamlError(lineNumber, "unexpected content after '...'");
        }

        result.Add(new StrictYamlLine(lineNumber, indent, content));
        return null;
    }

    private static bool IsDocumentMarker(string content) =>
        string.Equals(content, "---", StringComparison.Ordinal) || string.Equals(content, "...", StringComparison.Ordinal);

    private static (int Index, StrictYamlError? Error) SkipSpaces(string text, int start, int lineNumber)
    {
        var i = start;
        while (i < text.Length && text[i] == ' ')
        {
            i++;
        }

        return i < text.Length && text[i] == '\t'
            ? (i, new StrictYamlError(lineNumber, "tabs are not allowed"))
            : (i, null);
    }

    private static StrictYamlError? HandleMarker(string marker, int lineNumber, bool hasContent, ref bool sawEnd)
    {
        if (marker == "...")
        {
            sawEnd = true;
            return null;
        }

        return hasContent || sawEnd ? new StrictYamlError(lineNumber, "multiple YAML documents are not supported") : null;
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ParseBlock(int indent, int depth)
    {
        if (depth > MaxDepth)
        {
            return (null, new StrictYamlError(_lines[_pos].Number, "YAML nesting is too deep"));
        }

        return IsSequenceLine(_lines[_pos].Content) ? ParseList(indent, depth) : ParseMap(indent, depth);
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ParseMap(int indent, int depth)
    {
        var startLine = _lines[_pos].Number;
        var fields = new List<KeyValuePair<string, StrictYamlNode>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (_pos < _lines.Count && _lines[_pos].Indent == indent)
        {
            var (entry, entryErr) = ParseMapEntry(indent, depth, seen);
            if (entryErr is not null)
            {
                return (null, entryErr);
            }

            fields.Add(entry);
        }

        return (StrictYamlNode.Map(fields, startLine), null);
    }

    private (KeyValuePair<string, StrictYamlNode> Entry, StrictYamlError? Error) ParseMapEntry(int indent, int depth, HashSet<string> seen)
    {
        var line = _lines[_pos];
        if (IsSequenceLine(line.Content))
        {
            return (default, new StrictYamlError(line.Number, "unexpected sequence item in mapping"));
        }

        var colon = StrictYamlScalar.FindMappingColon(line.Content);
        if (colon < 0)
        {
            return (default, new StrictYamlError(line.Number, "expected 'key: value' mapping entry"));
        }

        var (key, keyErr) = StrictYamlScalar.ParseKey(line.Content[..colon], line.Number);
        if (keyErr is not null)
        {
            return (default, keyErr);
        }

        if (!seen.Add(key!)) // why: keyErr is null
        {
            return (default, new StrictYamlError(line.Number, $"duplicate key '{key}'"));
        }

        var (val, valErr) = ParseMapValue(line, colon, indent, depth);
        return valErr is not null ? (default, valErr) : (KeyValuePair.Create(key!, val!), null); // why: keyErr and valErr are null
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ParseMapValue(StrictYamlLine line, int colon, int indent, int depth)
    {
        var (restCol, tabErr) = SkipSpaces(line.Content, colon + 1, line.Number);
        if (tabErr is not null)
        {
            return (null, tabErr);
        }

        if (IsEmptyOrComment(line.Content, restCol))
        {
            _pos++;
            return ParseNestedAfterKey(indent, depth, line.Number);
        }

        return ParseInlineOrScalar(line, restCol, depth);
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ParseNestedAfterKey(int indent, int depth, int keyLine)
    {
        if (_pos >= _lines.Count)
        {
            return (StrictYamlNode.Scalar(string.Empty, keyLine), null);
        }

        var next = _lines[_pos];
        if (next.Indent > indent || (next.Indent == indent && IsSequenceLine(next.Content)))
        {
            return ParseBlock(next.Indent, depth + 1);
        }

        return (StrictYamlNode.Scalar(string.Empty, keyLine), null);
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ParseList(int indent, int depth)
    {
        var startLine = _lines[_pos].Number;
        var items = new List<StrictYamlNode>();
        while (_pos < _lines.Count && _lines[_pos].Indent == indent && IsSequenceLine(_lines[_pos].Content))
        {
            var (item, err) = ParseListItem(indent, depth);
            if (err is not null)
            {
                return (null, err);
            }

            items.Add(item!); // why: err is null
        }

        return (StrictYamlNode.List(items, startLine), null);
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ParseListItem(int indent, int depth)
    {
        var line = _lines[_pos];
        var (restCol, tabErr) = SkipSpaces(line.Content, 1, line.Number);
        if (tabErr is not null)
        {
            return (null, tabErr);
        }

        if (IsEmptyOrComment(line.Content, restCol))
        {
            _pos++;
            return _pos < _lines.Count && _lines[_pos].Indent > indent
                ? ParseBlock(_lines[_pos].Indent, depth + 1)
                : (StrictYamlNode.Scalar(string.Empty, line.Number), null);
        }

        return ParseInlineOrScalar(line, restCol, depth);
    }

    private (StrictYamlNode? Node, StrictYamlError? Error) ParseInlineOrScalar(StrictYamlLine line, int col, int depth)
    {
        if (line.Content[col] is '{' or '[')
        {
            return ParseFlowAt(col, depth);
        }

        _pos++;
        var (text, err) = StrictYamlScalar.ParseScalar(line.Content[col..], line.Number);
        return err is not null ? (null, err) : (StrictYamlNode.Scalar(text!, line.Number), null); // why: err is null
    }

    private static bool IsEmptyOrComment(string content, int col) => col == content.Length || content[col] == '#';

    private (StrictYamlNode? Node, StrictYamlError? Error) ParseFlowAt(int col, int depth)
    {
        var (node, nextIndex, err) = StrictYamlFlow.Parse(_lines, _pos, col, depth + 1);
        _pos = nextIndex;
        return (node, err);
    }

    private static bool IsSequenceLine(string content) => content == "-" || content.StartsWith("- ", StringComparison.Ordinal);
}
