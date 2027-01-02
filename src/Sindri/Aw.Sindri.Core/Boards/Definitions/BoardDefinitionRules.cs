using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>What a board file must hold beyond its shape. A finding names fields and positions, never a text of the file.</summary>
internal static partial class BoardDefinitionRules
{
    private const int MaxSlug = 63;   // why: the board's own ids are new names, so they are stricter than a workflow's: no '-' at an end and none doubled

    public static string? Wrong(BoardDefinition board) =>
        Head(board) ?? Columns(board.Columns)
        ?? Stages(board) ?? Bindings(board) ?? Events(board.Events ?? [])
        ?? BoardDefinitionFlowRules.Wrong(board)
        ?? BoardSettingRules.Wrong(board.Settings);

    public static bool IsSlug(string text) => text.Length <= MaxSlug && SlugPattern.IsMatch(text);

    // why: one line of at most DefaultBoard.MaxName characters with no outer spaces, as a board's own name
    public static bool IsName(string text) => string.Equals(DefaultBoard.Name(text), text, StringComparison.Ordinal) && !text.Contains('\uFEFF', StringComparison.Ordinal);

    private static string? Head(BoardDefinition board)
    {
        if (board.Definition != 1 || board.Version < 1)
        {
            return "'definition' must be 1 and 'version' a whole number above 0";
        }

        return IsSlug(board.Key) ? null : "'id' is lower-case words with '-', at most 63 characters";
    }

    private static string? Columns(IReadOnlyList<string> columns) =>
        columns.Count is > 0 and <= BoardDefinition.MaxEntries && columns.All(IsName) && new HashSet<string>(columns, StringComparer.OrdinalIgnoreCase).Count == columns.Count
            ? null
            : "'columns' needs 1 to 200 names of at most 80 characters, none empty and none twice";

    private static string? Stages(BoardDefinition board)
    {
        var stages = board.Stages ?? [];
        return Each(stages, "stage", s => Stage(s, board.Columns))
            ?? Doubled("stage", stages.Select(static s => s.Key));
    }

    private static string? Stage(BoardStage stage, IReadOnlyList<string> columns)
    {
        if (!IsSlug(stage.Key) || !IsName(stage.Title))
        {
            return "'id' is lower-case words with '-' and 'title' one line of at most 80 characters";
        }

        return Values(stage.Needs) && Values(stage.Gives)
            ? Card(stage.Column, stage.Then, stage.Workflow, columns) ?? Carried(stage.Inputs, stage.Filter)
            : "'needs' and 'gives' hold at most 200 names";
    }

    private static string? Bindings(BoardDefinition board) =>
        Each(board.Bindings ?? [], "binding", b => Binding(b, board.Columns));

    private static string? Binding(BoardDefinitionBinding binding, IReadOnlyList<string> columns)
    {
        if (binding.On is not (BoardBindingRules.EventEnter or BoardBindingRules.EventExit or BoardBindingRules.EventAction))
        {
            return "'on' is 'enter', 'exit' or 'action'";
        }

        var named = string.Equals(binding.On, BoardBindingRules.EventAction, StringComparison.Ordinal)
            ? binding.Action is { } action && IsName(action)
            : binding.Action is null;
        return named
            ? Card(binding.Column, binding.Then, binding.Workflow, columns) ?? Carried(binding.Inputs, binding.Filter)
            : "'action' is a name, given exactly when 'on' is 'action'";
    }

    private static string? Events(IReadOnlyList<BoardEvent> events) =>
        Each(events, "event", static e => IsSlug(e.Key) && IsWorkflow(e.Workflow) ? null : "'id' is lower-case words with '-' and 'workflow' a workflow's name, at most 63 characters")
            ?? Doubled("event", events.Select(static e => e.Key));

    private static string? Card(string column, string? then, string workflow, IReadOnlyList<string> columns)
    {
        if (!columns.Contains(column, StringComparer.Ordinal) || (then is not null && !columns.Contains(then, StringComparer.Ordinal)))
        {
            return "'column' or 'then' names a column that 'columns' doesn't have";
        }

        return IsWorkflow(workflow) ? null : "'workflow' is lower-case letters, digits and '-', starting with a letter or digit, at most 63";
    }

    private static bool IsWorkflow(string name) => WorkflowSlug.TryFrom(name, out _);

    private static string? Carried(IReadOnlyDictionary<string, string>? inputs, BoardBindingFilter? filter)
    {
        if (inputs is not null && (inputs.Count > BoardDefinition.MaxEntries || !inputs.All(static i => IsName(i.Key) && IsText(i.Value))))
        {
            return "'inputs' holds at most 200 entries: a name of at most 80 characters and a value of at most 300";
        }

        return filter is null || (IsText(filter.IssueKeyPrefix) && IsText(filter.SourceKind) && IsText(filter.TitleContains))
            ? null
            : "a text of 'filter' is at most 300 characters";
    }

    private static bool IsText(string? text) => text is null || text.Length <= BoardDefinition.MaxText;

    private static bool Values(IReadOnlyList<string>? names) =>
        names is null || (names.Count <= BoardDefinition.MaxEntries && names.All(IsName));

    // why: positions only; the id is a text of the file
    private static string? Doubled(string kind, IEnumerable<string> ids)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var position = 0;
        foreach (var id in ids)
        {
            position++;
            if (!seen.TryAdd(id, position))
            {
                return string.Create(CultureInfo.InvariantCulture, $"{kind} {seen[id]} and {kind} {position} have the same 'id'");
            }
        }

        return null;
    }

    private static string? Each<T>(IReadOnlyList<T> entries, string kind, Func<T, string?> rule)
    {
        if (entries.Count > BoardDefinition.MaxEntries)
        {
            return $"more than 200 {kind}s";
        }

        for (var i = 0; i < entries.Count; i++)
        {
            if (rule(entries[i]) is { } wrong)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{kind} {i + 1}: {wrong}");
            }
        }

        return null;
    }

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.None, 1000)]
    private static partial Regex SlugPattern { get; }
}
