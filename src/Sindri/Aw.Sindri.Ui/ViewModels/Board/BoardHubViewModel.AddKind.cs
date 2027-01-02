using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The kind and the column names in "+ Add board" (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The kinds to choose from.</summary>
    public IReadOnlyList<BoardKindChoice> BoardKinds { get; } = [BoardKindChoice.Standard, BoardKindChoice.Bugs, BoardKindChoice.Planned];

    /// <summary>The chosen kind.</summary>
    public BoardKindChoice SelectedBoardKind
    {
        get;
        set
        {
            var next = value ?? BoardKindChoice.Standard;
            if (ReferenceEquals(field, next))
            {
                return;
            }

            Set(ref field, next);
            NewBoardColumns = string.Join(", ", next.Columns);
            Changed(nameof(NewBoardRuns), nameof(HasNewBoardRuns));
        }
    } = BoardKindChoice.Standard;

    /// <summary>The column names as typed, separated by commas; empty for the default columns.</summary>
    public string NewBoardColumns
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, next);
            Changed(nameof(NewBoardRuns), nameof(HasNewBoardRuns));
        }
    } = string.Empty;

    /// <summary>What the new board's columns run, or empty.</summary>
    public string NewBoardRuns
    {
        get
        {
            var matched = PlannedKindSkills(SelectedBoardKind, ParsedNewBoardColumns());
            return matched.Count == 0
                ? string.Empty
                : Labels.BoardKindRuns(matched.Select(static s => $"{s.Column} /{s.Skill.Skill}"));
        }
    }

    /// <summary>True when at least one column of the new board runs a skill.</summary>
    public bool HasNewBoardRuns => NewBoardRuns.Length > 0;

    /// <summary>What is missing on the board just made, or empty.</summary>
    public string AddBoardNote
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasAddBoardNote));
        }
    } = string.Empty;

    /// <summary>True when the last board was made without some of its skills.</summary>
    public bool HasAddBoardNote => AddBoardNote.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Accessible name of the list of board kinds.</summary>
    public string NewBoardKindPrompt => Labels.BoardKindPrompt;

    /// <summary>Placeholder and accessible name of the column names box.</summary>
    public string NewBoardColumnsPrompt => Labels.BoardColumnsPrompt;
#pragma warning restore CA1822, MA0041

    private string[]? ParsedNewBoardColumns()
    {
        string[] parsed = [.. NewBoardColumns.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
        return parsed.Length == 0 ? null : parsed;
    }

    private static List<(string Column, ColumnSkillView Skill)> PlannedKindSkills(BoardKindChoice kind, string[]? columns)
    {
        if (kind.Skills.Count == 0 || columns is null)
        {
            return [];
        }

        var matched = new List<(string Column, ColumnSkillView Skill)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            if (!seen.Add(column))
            {
                continue;
            }

            var (_, skill) = kind.Skills.FirstOrDefault(s => string.Equals(s.Column, column, StringComparison.OrdinalIgnoreCase));
            if (skill is not null)
            {
                matched.Add((column, skill));
            }
        }

        return matched;
    }

    private async Task<string> SaveBoardKindAsync(Uri url, BoardRowView row, List<(string Column, ColumnSkillView Skill)> planned, CancellationToken cancellationToken)
    {
        if (planned.Count == 0)
        {
            return string.Empty;
        }

        var actual = ColumnMap(row.Columns);
        var missed = new List<string>();
        Error? firstError = null;
        for (var i = 0; i < planned.Count; i++)
        {
            var (column, skill) = planned[i];
            var target = actual.GetValueOrDefault(column, column);
            var body = new SaveBoardBindingBody(target, "enter", Workflow: null, Skills: [skill]);
            var saved = await _api.SaveBoardBinding(url, row.Id, body, cancellationToken).ConfigureAwait(true);
            if (!saved.IsError)
            {
                continue;
            }

            firstError ??= saved.Error;
            if (saved.Error.Kind == ErrorKind.Unavailable)
            {
                missed.AddRange(planned.Skip(i).Select(p => actual.GetValueOrDefault(p.Column, p.Column)));
                break;
            }

            missed.Add(target);
        }

        return missed.Count == 0 ? string.Empty : Labels.BoardKindPartly(missed, Labels.InstanceRefused(firstError!));   // why: every missed column sets firstError
    }

    private static Dictionary<string, string> ColumnMap(IReadOnlyList<string>? columns)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns ?? [])
        {
            if (column is not null)
            {
                _ = map.TryAdd(column, column);
            }
        }

        return map;
    }
}
