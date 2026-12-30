namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>One node of a document read by <see cref="StrictYamlReader"/>.</summary>
internal sealed class StrictYamlNode
{
    private StrictYamlNode(StrictYamlKind kind, int line, string text, IReadOnlyList<KeyValuePair<string, StrictYamlNode>> fields, IReadOnlyList<StrictYamlNode> items)
    {
        Kind = kind;
        Line = line;
        Text = text;
        Fields = fields;
        Items = items;
    }

    /// <summary>Gets the node kind.</summary>
    internal StrictYamlKind Kind { get; }

    /// <summary>Gets the 1-based line where the node began.</summary>
    internal int Line { get; }

    /// <summary>Gets the scalar text (empty for maps and lists).</summary>
    internal string Text { get; }

    /// <summary>Gets the map fields in source order.</summary>
    internal IReadOnlyList<KeyValuePair<string, StrictYamlNode>> Fields { get; }

    /// <summary>Gets the sequence items in source order.</summary>
    internal IReadOnlyList<StrictYamlNode> Items { get; }

    /// <summary>Creates a scalar node.</summary>
    internal static StrictYamlNode Scalar(string text, int line) => new(StrictYamlKind.Scalar, line, text, [], []);

    /// <summary>Creates a map node.</summary>
    internal static StrictYamlNode Map(IReadOnlyList<KeyValuePair<string, StrictYamlNode>> fields, int line) => new(StrictYamlKind.Map, line, string.Empty, fields, []);

    /// <summary>Creates a sequence node.</summary>
    internal static StrictYamlNode List(IReadOnlyList<StrictYamlNode> items, int line) => new(StrictYamlKind.List, line, string.Empty, [], items);

    /// <summary>Looks up a field in a map node, or null when absent or not a map.</summary>
    internal StrictYamlNode? Field(string key)
    {
        if (Kind != StrictYamlKind.Map)
        {
            return null;
        }

        foreach (var entry in Fields)
        {
            if (string.Equals(entry.Key, key, StringComparison.Ordinal))
            {
                return entry.Value;
            }
        }

        return null;
    }
}
