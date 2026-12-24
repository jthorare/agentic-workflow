using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The G-chords (screens spec §3, rev 7 §8): G, then a page's key within a second. The chord carries no modifier, so it
/// is the same on every platform; the ⌘ chords (⌘K, ⌘,) are Ctrl on Linux and Windows, which the window maps.
/// </summary>
internal sealed partial class ShellViewModel
{
    /// <summary>How long G waits for its second key (rev 7 §8).</summary>
    internal static readonly TimeSpan ChordWait = TimeSpan.FromSeconds(1);

    // The wait is a delay on the shell's clock, resumed on the context that started it (the UI thread), so nothing raises
    // PropertyChanged from a timer thread. A generation says which chord a finished wait belongs to.
    private CancellationTokenSource? _chordWait;
    private int _chordGeneration;

    /// <summary>True while G waits for its second key; the top bar shows <see cref="ChordHint"/>.</summary>
    public bool IsChordPending { get; private set; }

    /// <summary>The top bar's hint while a chord waits: "G …"; empty otherwise.</summary>
    public string ChordHint => IsChordPending ? Labels.GoKey + " …" : string.Empty;

    /// <summary>Home's Needs you list filter (G D sets <see cref="HomeFilter.Decisions"/>; any other page chord clears it).</summary>
    public HomeFilter HomeFilter { get; private set; }

    /// <summary>Feeds the chord one plain key (no modifier, not typed into a text field).</summary>
    /// <param name="key">The key's text: a letter or '.'.</param>
    /// <returns>True when the chord took the key (G, or the second key of a chord). Any other key cancels a waiting chord and is not taken.</returns>
    internal bool PressKey(string key)
    {
        if (!IsNavigationEnabled || !IsChromeVisible)
        {
            CancelChord();
            return false;
        }

        if (!IsChordPending)
        {
            if (!string.Equals(key, Labels.GoKey, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            StartChord();
            return true;
        }

        CancelChord();
        if (SpecialChord(key) is { } handled)
        {
            return handled;
        }

        if (SecondKey(key) is not { } target)
        {
            return false;
        }

        GoTo(target.Page, target.Filter);
        return true;
    }

    private bool? SpecialChord(string key) => key.ToUpperInvariant() switch
    {
        "T" => OpenTodoChord(),   // G T: Home with focus on the Todo panel (todo spec §3.3)
        "B" => OpenBoard(),       // G B: Work on the board (boards spec PR 4); nothing with the board hub's flag off
        "L" => OpenWall(),        // G L: Work on the live Wall (boards spec PR 12); keeps G U on Setup
        _ => null,
    };

    private bool OpenTodoChord()
    {
        OpenTodo();
        return true;
    }

    /// <summary>Cancels a waiting chord (any other unmodified key, Esc, a gate closing).</summary>
    internal void CancelChord()
    {
        _chordGeneration++;
        _chordWait?.Cancel();
        _chordWait?.Dispose();
        _chordWait = null;
        SetChord(pending: false);
    }

    private void StartChord()
    {
        CancelChord();
        var wait = new CancellationTokenSource();
        _chordWait = wait;
        SetChord(pending: true);
        _ = Expire(_chordGeneration, wait.Token);
    }

    private async Task Expire(int generation, CancellationToken token)
    {
        try
        {
            await Task.Delay(ChordWait, _clock, token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (generation == _chordGeneration)
        {
            CancelChord();
        }
    }

    private void SetHomeFilter(HomeFilter filter)
    {
        if (HomeFilter == filter)
        {
            return;
        }

        HomeFilter = filter;
        OnChanged(nameof(HomeFilter));
        OnChanged(nameof(IsTodoShown));
        UpdateNeedsYou();
        Reattend();   // Home's summary counts the rows the filter lets through
    }

    private static (PageId Page, HomeFilter Filter)? SecondKey(string key) => key.ToUpperInvariant() switch
    {
        "H" or "N" => (PageId.Home, HomeFilter.All),
        "D" => (PageId.Home, HomeFilter.Decisions),
        "P" => (PageId.Projects, HomeFilter.All),
        "Q" => (PageId.Work, HomeFilter.All),
        "C" => (PageId.Context, HomeFilter.All),
        "A" => (PageId.Agents, HomeFilter.All),
        "." or "S" => (PageId.System, HomeFilter.All),
        "V" => (PageId.Reviews, HomeFilter.All),
        "J" => (PageId.Jobs, HomeFilter.All),
        "O" => (PageId.Connections, HomeFilter.All),
        "M" => (PageId.Memory, HomeFilter.All),
        "W" => (PageId.Workflows, HomeFilter.All),
        "R" => (PageId.Resources, HomeFilter.All),
        "U" => (PageId.Settings, HomeFilter.All),   // Settings, at the setup checklist (ShowPage reveals it)
        _ => null,
    };

    private void SetChord(bool pending)
    {
        if (IsChordPending == pending)
        {
            return;
        }

        IsChordPending = pending;
        Changed(nameof(IsChordPending), nameof(ChordHint));
    }
}
