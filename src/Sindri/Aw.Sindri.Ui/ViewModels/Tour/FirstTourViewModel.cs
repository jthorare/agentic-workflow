namespace Aw.Sindri.Ui.ViewModels.Tour;

/// <summary>
/// Five-step first-run tour (#6111): welcome, the board, a card, the Mate, and Needs You.
/// Ported from Clawban, rust/apps/mac/src/screens/tour/mod.rs at aba9edb. See NOTICE.md.
/// </summary>
internal sealed class FirstTourViewModel : ObservableObject
{
    private static readonly string[] _stepProperties =
        [nameof(StepIndex), nameof(Current), nameof(StepCounter), nameof(Title), nameof(HasShortcut), nameof(CanGoBack), nameof(IsLastStep), nameof(PrimaryLabel)];

    private readonly Action? _onDismissed;
    private readonly TourStep[] _steps;
    private readonly TourStepDot[] _dots;

    internal FirstTourViewModel(Action? onDismissed = null)
    {
        _onDismissed = onDismissed;
        _steps = [.. Labels.TourSteps().Select(static (s, i) => new TourStep(i + 1, s.Id, s.Title, s.Body, s.Shortcut, s.Note))];
        _dots = [.. _steps.Select(static s => new TourStepDot(s.Number, Labels.TourDotName(s.Number, s.Title)))];
        SyncDots();
    }

    public IReadOnlyList<TourStep> Steps => _steps;
    public IReadOnlyList<TourStepDot> Dots => _dots;
    public bool IsOpen { get; private set => Set(ref field, value); }
    public bool HasSeen { get; private set => Set(ref field, value); }
    public int StepIndex { get; private set; }
    public TourStep Current => _steps[StepIndex];
    public string StepCounter => Labels.TourStepOf(StepIndex + 1, _steps.Length);
    public string Title => Current.Title;
    public bool HasShortcut => Current.Shortcut.Length > 0;
    public bool CanGoBack => StepIndex > 0;
    public bool IsLastStep => StepIndex == _steps.Length - 1;
    public string PrimaryLabel => IsLastStep ? Labels.TourDone : Labels.TourNext;
    public string BackLabel { get; } = Labels.TourBack;
    public string SkipLabel { get; } = Labels.TourSkip;
    public string DialogName { get; } = Labels.TourTitle;
    public string KeyboardHint { get; } = Labels.TourKeyboardHint;
    public string Announcement { get; private set => Set(ref field, value); } = Labels.TourTitle;
    public bool IsAnnouncing { get; private set => Set(ref field, value); } = true;

    internal void Restore(bool hasSeen) => HasSeen = hasSeen;

    internal bool OpenIfFirstRun()
    {
        if (HasSeen || IsOpen)
        {
            return false;
        }

        Open();
        return true;
    }

    internal void Open()
    {
        SetStep(0);
        IsOpen = true;
    }

    internal void Next()
    {
        if (!IsOpen)
        {
            return;
        }

        if (IsLastStep)
        {
            Close();
            return;
        }

        SetStep(StepIndex + 1);
    }

    internal void Back()
    {
        if (IsOpen && CanGoBack)
        {
            SetStep(StepIndex - 1);
        }
    }

    internal void GoToStep(int number)
    {
        if (IsOpen && number >= 1 && number <= _steps.Length)
        {
            SetStep(number - 1);
        }
    }

    internal void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        HasSeen = true;
        _onDismissed?.Invoke();
    }

    private void SetStep(int index)
    {
        StepIndex = index;
        SyncDots();
        Array.ForEach(_stepProperties, OnChanged);
        Announce();
    }

    private void SyncDots()
    {
        for (var i = 0; i < _dots.Length; i++)
        {
            _dots[i].IsCurrent = i == StepIndex;
            _dots[i].IsVisited = i < StepIndex;
        }
    }

    private void Announce()
    {
        var text = Labels.TourAnnounce(StepIndex + 1, _steps.Length, Title);
        if (string.Equals(Announcement, text, StringComparison.Ordinal))
        {
            IsAnnouncing = false;
            Announcement = Labels.TourTitle;
            IsAnnouncing = true;
        }

        Announcement = text;
    }
}
