using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the card's agent step said last (<see cref="BoardCardViewModel"/>, continued; issue 6762).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The message of the run's agent step that ended last; null until one has ended.</summary>
    public StepMessageViewModel? LastMessage { get; internal set { Set(ref field, value); OnChanged(nameof(HasLastMessage)); } }

    /// <summary>True when the card offers the message.</summary>
    public bool HasLastMessage => LastMessage is not null;

    /// <summary>The run the message is of.</summary>
    internal string LastMessageRun { get; set; } = string.Empty;

    /// <summary>The <see cref="RunPlace"/> the message was last read for.</summary>
    internal string? LastMessageReadFor { get; set; }

    /// <summary>Which run the card has and how far each of its steps is. It changes when a step starts or ends.</summary>
    internal string RunPlace => _latestRun is { } run
        ? string.Join('|', [LatestRunId, run.Status, run.CurrentStepId, .. (run.Steps ?? []).Select(static s => s.Id + "=" + s.Status)])
        : string.Empty;

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The button's words.</summary>
    public string LastMessageText => Labels.StepMessageOpen;
#pragma warning restore CA1822, MA0041
}
