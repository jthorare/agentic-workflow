namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Which of the run's steps the side rail draws (<see cref="BoardCardViewModel"/>, continued; issue 6809): the list takes the terminal's height, so it is closed until asked for.</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>True while the person has the whole step list open.</summary>
    public bool StepsOpen
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(StepsToggleText));
            OnChanged(nameof(StepsToggleName));
            RefreshShownSteps();
        }
    }

    /// <summary>The steps drawn now: all of them while open, else only where a running or waiting run stands (a failed one is named by its chip).</summary>
    public IReadOnlyList<BoardRunStepViewModel> ShownRunSteps { get; private set => Set(ref field, value); } = [];

    /// <summary>True when the rail has a step to draw.</summary>
    public bool HasShownRunSteps => ShownRunSteps.Count > 0;

    /// <summary>The words on the button that opens and closes the list.</summary>
    public string StepsToggleText => StepsOpen ? "Steps ▾" : "Steps ▸";

    /// <summary>What a screen reader says on that button.</summary>
    public string StepsToggleName => StepsOpen ? "Hide the run's steps" : "Show the run's steps";

    /// <summary>Opens or closes the whole step list.</summary>
    internal void ToggleSteps() => StepsOpen = !StepsOpen;

    private void RefreshShownSteps()
    {
        var next = StepsOpen ? RunSteps
            : HasActiveRun ? [.. RunSteps.Where(static s => s.IsRunning || s.IsStale || s.IsWaiting || s.IsFailed)]
            : [];
        if (!next.SequenceEqual(ShownRunSteps))
        {
            ShownRunSteps = next;
            OnChanged(nameof(HasShownRunSteps));
        }
    }
}
