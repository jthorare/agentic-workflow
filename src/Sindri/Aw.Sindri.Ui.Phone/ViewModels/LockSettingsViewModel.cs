using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>When the app asks for its owner. Anything that makes the lock weaker asks the owner first.</summary>
internal sealed class LockSettingsViewModel : ObservableObject
{
    private static readonly int[] _minutes = [0, 1, 5, 15];

    private readonly Func<bool, TimeSpan, Task<string?>> _change;

    private readonly IReadOnlyList<(TimeSpan After, LockChoice Choice)> _choices;

    /// <summary>The screen.</summary>
    /// <param name="on">Whether the lock is on.</param>
    /// <param name="after">How long it waits.</param>
    /// <param name="change">Changes both; says what went wrong, or null.</param>
    /// <param name="back">What Computers does.</param>
    internal LockSettingsViewModel(bool on, TimeSpan after, Func<bool, TimeSpan, Task<string?>> change, Action back)
    {
        (IsOn, After, _change) = (on, after, change);
        Toggle = new PhoneCommand(() => Change(!IsOn, After));
        Back = new PhoneCommand(back);
        _choices = [.. _minutes.Select(static m => TimeSpan.FromMinutes(m)).Select(t =>
            (t, new LockChoice(PhoneLabels.LockAfter(on: true, t), t == after, new PhoneCommand(() => Change(IsOn, t)))))];
        Choices = [.. _choices.Select(static c => c.Choice)];
    }

    /// <summary>Gets a value indicating whether the lock is on.</summary>
    public bool IsOn { get; private set; }

    /// <summary>Gets how long the lock waits.</summary>
    internal TimeSpan After { get; private set; }

    /// <summary>Gets the times to choose from.</summary>
    public IReadOnlyList<LockChoice> Choices { get; }

    /// <summary>Gets what went wrong, or null.</summary>
    public string? Problem
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets what the switch does.</summary>
    public PhoneCommand Toggle { get; }

    /// <summary>Gets what Computers does.</summary>
    public PhoneCommand Back { get; }

    private async Task Change(bool on, TimeSpan after)
    {
        // why: the same refusal twice must be seen to go and come back
        Problem = null;
        Problem = await _change(on, after).ConfigureAwait(true);
        if (Problem is null)
        {
            (IsOn, After) = (on, after);
        }

        // Told even when refused: the switch on the screen has moved and must go back.
        OnChanged(nameof(IsOn));
        foreach (var (time, choice) in _choices)
        {
            choice.IsOn = time == After;
        }
    }
}
