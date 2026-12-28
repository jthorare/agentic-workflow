using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>The parsed 'board.yaml' of a shared board (docs/workflows/shared-boards.md, schemas/board-definition.schema.json).</summary>
/// <param name="Definition">The format's version; this build reads 1.</param>
/// <param name="Key">The board's id, which names its folder.</param>
/// <param name="Version">The board's version: grows by 1 with every change of the folder.</param>
/// <param name="Columns">The columns, left to right.</param>
/// <param name="Stages">The stages of a card.</param>
/// <param name="Bindings">The other column bindings.</param>
/// <param name="Events">The workflows no column starts.</param>
/// <param name="Settings">The values that differ per computer, by name.</param>
public sealed partial record BoardDefinition(
    int Definition,
    [property: JsonPropertyName("id")] string Key,
    int Version,
    IReadOnlyList<string> Columns,
    IReadOnlyList<BoardStage>? Stages = null,
    IReadOnlyList<BoardDefinitionBinding>? Bindings = null,
    IReadOnlyList<BoardEvent>? Events = null,
    IReadOnlyDictionary<string, BoardSetting>? Settings = null)
{
    /// <summary>The board file's name in its folder.</summary>
    public const string FileName = "board.yaml";

    /// <summary>The most entries of one list or map of the file.</summary>
    public const int MaxEntries = 200;

    /// <summary>The longest value of an input or of a filter's text.</summary>
    public const int MaxText = 300;

    /// <summary>The setting a place names, when the whole of <paramref name="text"/> is '@board.&lt;setting&gt;@'.</summary>
    /// <param name="text">The value.</param>
    /// <returns>The setting's name, or null.</returns>
    public static string? Setting(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var match = PlacePattern.Match(text);
        return match.Success && match.Length == text.Length ? match.Groups["name"].Value : null;
    }

    /// <summary>The place that stands for <paramref name="setting"/>.</summary>
    /// <param name="setting">The setting's name.</param>
    /// <returns>'@board.&lt;setting&gt;@'.</returns>
    public static string PlaceOf(string setting) => "@board." + setting + "@";

    /// <summary>
    /// Reads a board file's JSON form. It refuses a field the format doesn't know, a field written twice and every 'null', and it never throws on any text.
    /// The refusal says the rule and the entry by its position, and repeats no name or value of the file.
    /// </summary>
    /// <param name="json">The JSON.</param>
    /// <returns>The board, or SND-BOARD-011 saying what is wrong.</returns>
    public static Result<BoardDefinition> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        byte[] utf8 = [];
        try
        {
            utf8 = StrictUtf8.GetBytes(json);
            if (NullAt(utf8) is { } at)
            {
                return Refused(BoardDefinitionPlace.Of(utf8, at + 1) + ": no value may be null");
            }

            // why: only the text 'null' reads as no board, and NullAt refused it
            var board = JsonSerializer.Deserialize(utf8, BoardDefinitionJsonContext.Default.BoardDefinition)!;
            return BoardDefinitionRules.Wrong(board) is { } wrong ? Refused(wrong) : board;
        }
        catch (JsonException ex)
        {
            // why: ex.Message and ex.Path hold field names and keys of the file, which may be private; only the place made from the position leaves this method.
            return Refused(BoardDefinitionPlace.Of(utf8, Offset(utf8, ex)) + ": not JSON, a missing, unknown or doubled field, or a value of the wrong type");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // why: half of a surrogate pair throws these, from the encoder or from the first read of a string.
            return Refused("the text holds a character that is not valid");
        }
    }

    /// <summary>The board's JSON form.</summary>
    /// <returns>The JSON.</returns>
    public string Write() => JsonSerializer.Serialize(this, BoardDefinitionJsonContext.Default.BoardDefinition);

    /// <summary>Every workflow slug the board file names.</summary>
    /// <returns>The slugs.</returns>
    public IEnumerable<string> Workflows() => (Stages ?? []).Select(static s => s.Workflow)
        .Concat((Bindings ?? []).Select(static b => b.Workflow))
        .Concat((Events ?? []).Select(static e => e.Workflow));

    private static UTF8Encoding StrictUtf8 { get; } = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static Result<BoardDefinition> Refused(string what) => SindriErrors.BoardDefinitionInvalid.With(what);

    // why: the typed read lets a null into a list or a map, and into every optional field; the format has no null anywhere.
    private static long? NullAt(ReadOnlySpan<byte> utf8)
    {
        var reader = new Utf8JsonReader(utf8);
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                return reader.TokenStartIndex;
            }
        }

        return null;
    }

    // why: the exception counts lines and the bytes in a line; the place is found by the byte in the whole text
    private static long Offset(ReadOnlySpan<byte> utf8, JsonException ex)
    {
        var start = 0;
        for (var line = 0L; line < ex.LineNumber; line++)
        {
            start += utf8[start..].IndexOf((byte)'\n') + 1;
        }

        return start + (ex.BytePositionInLine ?? 0);
    }

    [GeneratedRegex(@"@board\.(?<name>[a-z][a-zA-Z0-9.-]*)@", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex PlacePattern { get; }
}
