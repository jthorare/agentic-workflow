using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>
/// Says where in a board file a byte of its JSON form stands, as 'stage 2, 'then''. It uses only the format's field names and positions, never a key of
/// the file, and no line: the JSON made from a YAML file is one line, so its lines are not the file's.
/// </summary>
internal static class BoardDefinitionPlace
{
    // why: the JSON context has type info for every type of the format, so '!' holds and a new field is named without a second list
    private static readonly HashSet<string> _fields = new(
        new[] { typeof(BoardDefinition), typeof(BoardStage), typeof(BoardDefinitionBinding), typeof(BoardEvent), typeof(BoardSetting), typeof(BoardBindingFilter) }
            .SelectMany(static type => BoardDefinitionJsonContext.Default.GetTypeInfo(type)!.Properties.Select(static p => p.Name)),
        StringComparer.Ordinal);

    private static readonly Dictionary<string, string> _entries = new(StringComparer.Ordinal)
    {
        ["columns"] = "column",
        ["stages"] = "stage",
        ["bindings"] = "binding",
        ["events"] = "event",
        ["needs"] = "need",
        ["gives"] = "give",
        ["options"] = "option",
        ["settings"] = "setting",
        ["inputs"] = "input",
    };

    /// <summary>The place of the last token of <paramref name="json"/> that starts before <paramref name="end"/>.</summary>
    public static string Of(ReadOnlySpan<byte> json, long end)
    {
        var open = new List<Level>();
        var reader = new Utf8JsonReader(json);
        try
        {
            while (reader.Read() && reader.TokenStartIndex < end)
            {
                Step(ref reader, open);
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // why: the text is not JSON from here on, or a key is half a surrogate pair; what was read so far is the place
        }

        return Words(open);
    }

    private static void Step(ref Utf8JsonReader reader, List<Level> open)
    {
        var top = open.Count > 0 ? open[^1] : null;
        var token = reader.TokenType;
        if (token == JsonTokenType.PropertyName)
        {
            top?.Member(reader.GetString());
        }
        else if (token is JsonTokenType.EndObject or JsonTokenType.EndArray)
        {
            open.RemoveAt(open.Count - 1);
        }
        else
        {
            top?.Item();
            if (token is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                open.Add(Opened(top, token == JsonTokenType.StartArray));
            }
        }
    }

    private static Level Opened(Level? parent, bool isList)
    {
        var isMap = !isList && parent is { IsMap: false } && (string.Equals(parent.Field, "settings", StringComparison.Ordinal) || string.Equals(parent.Field, "inputs", StringComparison.Ordinal));
        // why: only a known field names a list; a list under an unknown field or inside a list has no entry of its own
        return new Level(parent?.Field, isList, isMap);
    }

    private static string Words(List<Level> open)
    {
        var words = open.Select((level, i) => Word(level, i + 1 < open.Count ? open[i + 1] : null)).OfType<string>().ToList();
        return words.Count == 0 ? "the file" : string.Join(", ", words);
    }

    // why: a list or a map names its entry, so the field that holds it is left to it
    private static string? Word(Level level, Level? child)
    {
        if (level.IsList || level.IsMap)
        {
            if (level.Name is not { } name)
            {
                return null;
            }

            // why: a list where the format has none keeps the name of its field
            return _entries.TryGetValue(name, out var entry) ? Entry(name, entry, level.Position) : $"'{name}'";
        }

        return level.Field is { } field && child is not ({ IsList: true } or { IsMap: true }) ? $"'{field}'" : null;
    }

    private static string Entry(string name, string entry, int position) =>
        position > 0 ? string.Create(CultureInfo.InvariantCulture, $"{entry} {position}") : $"'{name}'";

    // why: one open list or object; 'Name' is the field that holds it, and an entry of a list keeps that name
    private sealed class Level(string? name, bool isList, bool isMap)
    {
        public string? Name { get; } = name;

        public bool IsList { get; } = isList;

        public bool IsMap { get; } = isMap;

        public string? Field { get; private set; }

        public int Position { get; private set; }

        public void Member(string? key)
        {
            if (IsMap)
            {
                Position++;
            }
            else
            {
                Field = key is not null && _fields.Contains(key) ? key : null;
            }
        }

        public void Item()
        {
            if (IsList)
            {
                Position++;
            }
        }
    }
}
