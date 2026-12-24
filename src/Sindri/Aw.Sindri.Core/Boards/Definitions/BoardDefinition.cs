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
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed partial record BoardDefinition(
    int Definition,
    [property: JsonPropertyName("id")] string Key,
    int Version,
    IReadOnlyList<string> Columns,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<BoardStage>? Stages = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<BoardDefinitionBinding>? Bindings = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<BoardEvent>? Events = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, BoardSetting>? Settings = null)
{
    /// <summary>The board file's name in its folder.</summary>
    public const string FileName = "board.yaml";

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

    /// <summary>Reads a board file's JSON form; any field the format doesn't know is refused.</summary>
    /// <param name="json">The JSON.</param>
    /// <returns>The board, or SND-BOARD-011 saying what is wrong.</returns>
    public static Result<BoardDefinition> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        BoardDefinition? board;
        try
        {
            board = JsonSerializer.Deserialize(json, BoardDefinitionJsonContext.Default.BoardDefinition);
        }
        catch (JsonException ex)
        {
            return SindriErrors.BoardDefinitionInvalid.With(ex.Message);
        }

        return board is null ? SindriErrors.BoardDefinitionInvalid.With("the board file is empty") : board.Checked();
    }

    /// <summary>The board's JSON form.</summary>
    /// <returns>The JSON.</returns>
    public string Write() => JsonSerializer.Serialize(this, BoardDefinitionJsonContext.Default.BoardDefinition);

    /// <summary>Every workflow slug the board file names.</summary>
    /// <returns>The slugs.</returns>
    public IEnumerable<string> Workflows() => (Stages ?? []).Select(static s => s.Workflow)
        .Concat((Bindings ?? []).Select(static b => b.Workflow))
        .Concat((Events ?? []).Select(static e => e.Workflow));

    private Result<BoardDefinition> Checked() =>
        (Shape() ?? Columned() ?? Set()) is { } wrong ? SindriErrors.BoardDefinitionInvalid.With(wrong) : this;

    private string? Shape()
    {
        if (Definition != 1 || Version < 1)
        {
            return "'definition' must be 1 and 'version' a whole number above 0";
        }

        return Columns is not { Count: > 0 } || Workflows().Prepend(Key).Any(static slug => !SlugPattern.IsMatch(slug))
            ? "'columns' needs one column at least; ids and workflows are lower-case words with '-'"
            : null;
    }

    private string? Columned()
    {
        var known = new HashSet<string>(Columns, StringComparer.Ordinal);
        var used = (Stages ?? []).SelectMany(static s => new[] { s.Column, s.Then })
            .Concat((Bindings ?? []).SelectMany(static b => new[] { b.Column, b.Then }));
        if (used.Any(c => c is not null && !known.Contains(c)))
        {
            return "a stage or binding names a column that 'columns' doesn't have";
        }

        return (Bindings ?? []).Any(static b => b.On is not ("enter" or "exit" or "action"))
            ? "a binding's 'on' is 'enter', 'exit' or 'action'"
            : null;
    }

    private string? Set() =>
        (Settings ?? new Dictionary<string, BoardSetting>(StringComparer.Ordinal)).Any(static s => !SettingNamePattern.IsMatch(s.Key) || !BoardSettingType.All.Contains(s.Value.Type, StringComparer.Ordinal))
            ? $"a setting's name is lower-case words with '.' or '-', and its type one of {string.Join(", ", BoardSettingType.All)}"
            : null;

    [GeneratedRegex(@"@board\.(?<name>[a-z][a-z0-9.-]*)@", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex PlacePattern { get; }

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.None, 1000)]
    private static partial Regex SlugPattern { get; }

    [GeneratedRegex(@"\A[a-z][a-z0-9.-]*\z", RegexOptions.None, 1000)]
    private static partial Regex SettingNamePattern { get; }
}
