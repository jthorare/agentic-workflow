using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The top bar's health pill (UI spec §3.2, §4.1, §11.3): a dot, a glyph and the state's word, then how fresh the views
/// are. It maps the shell's state to words; the connection (<see cref="HealthViewModel"/>) decides the state.
/// </summary>
internal sealed class HealthPill : ObservableObject
{
    // The views' own problems (stalled, replaying): the shell's banner says them once, and the pill's word is the state.
    private static readonly HashSet<string> _viewsCodes = new(["SND-VIEW-001", "SND-API-010"], StringComparer.Ordinal);

    // The control plane's own problems (the views, the running build, stuck workflow instances): only these keep the Control plane card's word off Healthy (#4035).
    // SND-ENGINE-002 is here on purpose (#4138): a workflow instance waiting on a signal with no timer means the engine the control plane runs is stuck, so the card says so.
    private static readonly HashSet<string> _processCodes = new(["SND-VIEW-001", "SND-API-010", "SND-BUILD-001", "SND-ENGINE-002"], StringComparer.Ordinal);

    /// <summary>The state's glyph (§11.3): ✓ running, ⌛ stale, ✕ not running or unreadable; none while connecting.</summary>
    public StateGlyph Glyph
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasGlyph));
        }
    }

    /// <summary>The state's word. After three failed refreshes it stays "stale"; the shell's banner says Sindri isn't responding.</summary>
    public string Word { get; private set => Set(ref field, value); } = Labels.Connecting;

    /// <summary>The Control plane card's glyph: the pill's, but without the profile override, since the profile is not a control-plane row.</summary>
    public StateGlyph ProcessGlyph { get; private set => Set(ref field, value); } = StateGlyph.None;

    /// <summary>The Control plane card's word: the pill's, but without the unreadable-profile override (a missing profile still reads Not set up).</summary>
    public string ProcessWord { get; private set => Set(ref field, value); } = Labels.Connecting;

    /// <summary>The Control plane card's accessible name: <see cref="Text"/> with <see cref="ProcessWord"/> in place of the word.</summary>
    public string ProcessText { get; private set => Set(ref field, value); } = Labels.Connecting;

    /// <summary>True while a start runs and nothing answers yet: the word is Starting, with the busy mark and no glyph.</summary>
    public bool IsStarting { get; private set => Set(ref field, value); }

    /// <summary>"updated Ns ago" once connected, "stale" when unreadable, or empty.</summary>
    public string Age
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasAge));
        }
    } = string.Empty;

    /// <summary>Any problem the status's health names, in words as served (§3.2: "index failed"); empty otherwise.</summary>
    public string Problems
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasProblems));
        }
    } = string.Empty;

    /// <summary>True when the pill names problems.</summary>
    public bool HasProblems => Problems.Length > 0;

    /// <summary>True when the state has a glyph; while connecting it has none, and the pill drops the glyph's slot (S1).</summary>
    public bool HasGlyph => Glyph != StateGlyph.None;

    /// <summary>True when the pill shows an age after its word.</summary>
    public bool HasAge => Age.Length > 0;

    /// <summary>The pill in words (its accessible name): the word, and the age after a separator.</summary>
    public string Text { get; private set => Set(ref field, value); } = Labels.Connecting;

    /// <summary>True when the dot shows a healthy control plane.</summary>
    public bool IsHealthy { get; private set => Set(ref field, value); }

    /// <summary>True when the dot shows stale views.</summary>
    public bool IsStale { get; private set => Set(ref field, value); }

    /// <summary>True when the dot shows nothing to follow: not running, unreadable, or a version mismatch.</summary>
    public bool IsDown { get; private set => Set(ref field, value); }

    /// <summary>Stale after three failed refreshes (§4.1): the shell shows "Sindri not responding: run sindri doctor" in a banner.</summary>
    public bool IsNotResponding { get; private set => Set(ref field, value); }

    /// <summary>The views shown are stale (R3, §4.1): stale, or unreadable with the last data kept.</summary>
    public bool IsDataStale { get; private set => Set(ref field, value); }

    /// <summary>Stale: the Refresh button beside the pill (§4.1).</summary>
    public bool IsRefreshShown => IsStale;

    /// <summary>Words the pill for a state.</summary>
    /// <param name="state">The shell's state.</param>
    /// <param name="age">How long since the views were last heard from.</param>
    /// <param name="notResponding">True after three failed refreshes while stale.</param>
    /// <param name="health">The status's health (E-14), or null before API P2.</param>
    /// <param name="profile">What the profile file and a running start say beside the server's word.</param>
    internal void Show(ShellState state, TimeSpan age, bool notResponding, HealthView? health = null, PillProfile profile = default)
    {
        var normal = NormalWord(health, profile);
        (Glyph, Word, Age) = Words(state, age, normal);
        var own = Own(health);
        (ProcessGlyph, ProcessWord, _) = Words(state, age, NormalWord(own, profile with { Unreadable = false }));
        SayStarting(state, profile.Starting);
        Problems = state == ShellState.Normal && health is not null ? string.Join(" · ", health.Problems.Where(p => !_viewsCodes.Contains(p.Code)).Select(p => p.Clause ?? p.Text)) : string.Empty;
        Text = string.Join(" · ", ((string[])[Word, Age, Problems]).Where(t => t.Length > 0));
        var ownProblems = state == ShellState.Normal && own is not null ? string.Join(" · ", own.Problems.Where(p => !_viewsCodes.Contains(p.Code)).Select(p => p.Clause ?? p.Text)) : string.Empty;
        ProcessText = string.Join(" · ", ((string[])[ProcessWord, Age, ownProblems]).Where(t => t.Length > 0));
        IsHealthy = state == ShellState.Normal && normal.Healthy;
        var stale = state == ShellState.Stale;
        if (stale != IsStale)
        {
            IsStale = stale;
            OnChanged(nameof(IsRefreshShown));
        }

        IsNotResponding = stale && notResponding;
        IsDataStale = state is ShellState.Stale or ShellState.Unreadable;
        IsDown = Down(state, IsStarting);
    }

    // The dot's down look: nothing to follow. A start that runs is not down yet.
    private static bool Down(ShellState state, bool starting) =>
        !starting && state is ShellState.NotRunning or ShellState.Unreadable or ShellState.VersionMismatch;

    // While a start runs, a Sindri that is down is Starting, not Not running (#3672): no glyph, the view draws the busy mark.
    private void SayStarting(ShellState state, StartingState? starting)
    {
        IsStarting = state == ShellState.NotRunning && starting is not null;
        if (IsStarting)
        {
            (Glyph, Word, ProcessGlyph, ProcessWord) = (StateGlyph.None, Labels.Starting, StateGlyph.None, Labels.ProcessStarting(starting?.Seconds));
        }
    }

    /// <summary>A start that runs.</summary>
    /// <param name="Seconds">Whole seconds it has run, or null when the app doesn't count it.</param>
    internal readonly record struct StartingState(int? Seconds);

    /// <summary>What the app knows beside the server's word: the profile file (the server ignores it, so the pill must not trust a "healthy" next to a missing or unreadable one) and a start that runs.</summary>
    /// <param name="Missing">True on a home with no profile yet: the pill says Not set up instead of Healthy.</param>
    /// <param name="Unreadable">True when the profile file can't be read: the pill says needs a look instead of Healthy.</param>
    /// <param name="Starting">The start that runs, or null.</param>
    internal readonly record struct PillProfile(bool Missing = false, bool Unreadable = false, StartingState? Starting = null);

    private static (StateGlyph Glyph, string Word, string Age) Words(ShellState state, TimeSpan age, (StateGlyph Glyph, string Word, bool Healthy) normal) => state switch
    {
        ShellState.Normal => (normal.Glyph, normal.Word, Labels.UpdatedAgo(age)),
        ShellState.Stale => (StateGlyph.Stale, Labels.Stale, Labels.UpdatedAgo(age)),
        ShellState.NotRunning => (StateGlyph.Down, Labels.NotRunning, string.Empty),
        ShellState.Unreadable => (StateGlyph.Down, Labels.Unreadable, Labels.Stale),
        ShellState.VersionMismatch => (StateGlyph.Down, Labels.VersionMismatch, string.Empty),
        ShellState.Connecting => (StateGlyph.None, Labels.Connecting, string.Empty),
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, message: null),
    };

    // The word, glyph and healthy flag for a running shell: the profile overrides a "healthy" word only.
    private static (StateGlyph Glyph, string Word, bool Healthy) NormalWord(HealthView? health, PillProfile profile)
    {
        var healthy = IsHealthyWord(health);
        return (healthy, health) switch
        {
            (true, _) when profile.Unreadable => (StateGlyph.Warning, Labels.PillNeedsLook, false),
            // "Not set up" on purpose (#4138): a missing profile is a setup step still to do, not a degraded service, so it never reads Degraded.
            (true, _) when profile.Missing => (StateGlyph.None, Labels.NotSetUp, false),
            (_, not null) => (Glyphs(health.Word), Labels.HealthWord(health.Word), healthy),
            _ => (StateGlyph.Ok, Labels.Running, true),
        };
    }

    // The health the Control plane card reads: a degraded word with no problem of the control plane's own is healthy there; stalled and rebuilding keep their words.
    private static HealthView? Own(HealthView? health) =>
        health is not null && string.Equals(health.Word, "degraded", StringComparison.Ordinal) && !health.Problems.Any(p => _processCodes.Contains(p.Code))
            ? health with { Word = "healthy", Problems = [] }
            : health;

    private static bool IsHealthyWord(HealthView? health) => health is null || string.Equals(health.Word, "healthy", StringComparison.Ordinal);

    // §11.3: healthy ✓, rebuilding ⌛ (the views are catching up), degraded △, stalled ✕; always beside the word.
    private static StateGlyph Glyphs(string word) => word switch
    {
        "healthy" => StateGlyph.Ok,
        "rebuilding" => StateGlyph.Stale,
        "degraded" => StateGlyph.Warning,
        _ => StateGlyph.Down,
    };
}
