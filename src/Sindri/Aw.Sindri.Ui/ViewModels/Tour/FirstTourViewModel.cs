namespace Aw.Sindri.Ui.ViewModels.Tour;

/// <summary>The five-step first-run tour of the app (#6111): board, card, Mate, and Needs You.</summary>
internal sealed class FirstTourViewModel : ObservableObject
{
    private readonly Action? _onDismissed;

    /// <summary>Builds the first-run tour view model.</summary>
    /// <param name="onDismissed">Called once when the tour closes (finished or skipped) so the shell can remember it.</param>
    internal FirstTourViewModel(Action? onDismissed = null)
    {
        _onDismissed = onDismissed;
    }

    /// <summary>The five steps of the tour, in order.</summary>
    public IReadOnlyList<TourStep> Steps { get; } = [];

    /// <summary>The five step indicator dots, in order.</summary>
    public IReadOnlyList<TourStepDot> Dots { get; } = [];

    /// <summary>True while the tour overlay is open.</summary>
    public bool IsOpen { get; private set => Set(ref field, value); }

    /// <summary>True once the tour was finished, skipped, or restored as already seen.</summary>
    public bool HasSeen { get; private set => Set(ref field, value); }

    /// <summary>The 0-based index of the step shown.</summary>
    public int StepIndex { get; private set; }

    /// <summary>The step currently shown.</summary>
    public TourStep Current => Steps[StepIndex];

    /// <summary>The step counter ("Step 1 of 5").</summary>
    public string StepCounter { get; } = string.Empty;

    /// <summary>The current step's title.</summary>
    public string Title { get; } = string.Empty;

    /// <summary>The current step's description.</summary>
    public string Body { get; } = string.Empty;

    /// <summary>The current step's keyboard shortcut, or empty.</summary>
    public string Shortcut { get; } = string.Empty;

    /// <summary>What the current step's shortcut does, or empty.</summary>
    public string ShortcutNote { get; } = string.Empty;

    /// <summary>True when the current step shows a shortcut.</summary>
    public bool HasShortcut { get; }

    /// <summary>True on steps 2 through 5.</summary>
    public bool CanGoBack { get; }

    /// <summary>True on the last step.</summary>
    public bool IsLastStep { get; }

    /// <summary>The primary button's label ("Next" or "Done").</summary>
    public string PrimaryLabel { get; } = string.Empty;

    /// <summary>The Back button's label.</summary>
    public string BackLabel { get; } = string.Empty;

    /// <summary>The Skip button's label.</summary>
    public string SkipLabel { get; } = string.Empty;

    /// <summary>The tour dialog's accessible name.</summary>
    public string DialogName { get; } = string.Empty;

    /// <summary>The footer keyboard hint.</summary>
    public string KeyboardHint { get; } = string.Empty;

    /// <summary>The polite live region's text; never empty.</summary>
    public string Announcement { get; private set => Set(ref field, value); } = "Tour";

    /// <summary>True while the live region speaks.</summary>
    public bool IsAnnouncing { get; private set => Set(ref field, value); } = true;

    /// <summary>Applies the persisted seen flag without opening the tour or writing back.</summary>
    /// <param name="hasSeen">True when the user already completed or skipped the tour.</param>
    internal void Restore(bool hasSeen)
    {
        HasSeen = hasSeen;
        throw new NotSupportedException();
    }

    /// <summary>Opens the tour on a first run when it has not been seen and is not already open.</summary>
    /// <returns>True when the tour opened.</returns>
    internal bool OpenIfFirstRun()
    {
        IsOpen = false;
        throw new NotSupportedException();
    }

    /// <summary>Opens or replays the tour from step 1.</summary>
    internal void Open()
    {
        StepIndex = 0;
        Announcement = "Tour";
        IsAnnouncing = true;
        throw new NotSupportedException();
    }

    /// <summary>Moves to the next step, or finishes and closes on the last step.</summary>
    internal void Next()
    {
        StepIndex = 0;
        throw new NotSupportedException();
    }

    /// <summary>Moves to the previous step, stopping at step 1.</summary>
    internal void Back()
    {
        StepIndex = 0;
        throw new NotSupportedException();
    }

    /// <summary>Jumps directly to a 1-based step number, ignoring out-of-range numbers.</summary>
    /// <param name="number">The 1-based step number (1 to 5).</param>
    internal void GoToStep(int number)
    {
        StepIndex = number;
        throw new NotSupportedException();
    }

    /// <summary>Closes the tour and marks it seen.</summary>
    internal void Close()
    {
        if (IsOpen)
        {
            _onDismissed?.Invoke();
        }

        throw new NotSupportedException();
    }
}
