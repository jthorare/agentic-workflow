using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One configured stage-to-workflow binding row in BoardSettingsPanel (issue 5524).</summary>
internal sealed class BoardBindingItemViewModel : ObservableObject
{
    internal BoardBindingItemViewModel(BoardBindingRowView row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Id = row.Id;
        Board = row.Board;
        Column = BoardText.Clean(row.Column);
        Event = row.Event;
        Workflow = BoardText.Clean(row.Workflow);
        OutcomeDestination = row.OutcomeDestination is { Length: > 0 } dest ? BoardText.Clean(dest) : null;
        Paused = row.Paused;
        Revision = row.Revision;
        WorkflowRevision = row.WorkflowRevision;
    }

    public string Id { get; }

    public string Board { get; }

    public string Column { get; }

    public string Event { get; }

    public string Workflow { get; }

    public string? OutcomeDestination { get; }

    public bool Paused { get; }

    public long Revision { get; }

    public int WorkflowRevision { get; }

    public bool IsActive => !Paused;

    public string TriggerText => Event switch
    {
        "enter" => Labels.BoardTriggerEnter,
        "exit" => Labels.BoardTriggerExit,
        _ => Event,
    };

    public string DestinationText => OutcomeDestination is { Length: > 0 } dest ? $"→ {dest}" : string.Empty;

    public bool HasDestination => OutcomeDestination is { Length: > 0 };

    public string StateText => Paused ? Labels.BoardBindingPaused : Labels.BoardBindingActive;

    public string ToggleStateText => Paused ? Labels.BoardBindingResume : Labels.BoardBindingPause;

    public string ToggleStateName => $"{ToggleStateText} {Workflow} on {Column}";

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    public string RemoveText => Labels.BoardBindingRemove;
#pragma warning restore CA1822, MA0041

    public string RemoveName => $"{Labels.BoardBindingRemove} {Workflow} on {Column}";

    public string AccessibleName => $"{Column}: {TriggerText} {Workflow}, {StateText}";
}
