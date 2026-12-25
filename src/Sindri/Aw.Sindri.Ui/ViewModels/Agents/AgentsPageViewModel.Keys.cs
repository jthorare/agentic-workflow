namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>
/// The Agents page's keys (<see cref="AgentsPageViewModel"/>, continued; collector spec CU-1, Q6): J / K walk the drawn rows, Enter opens the
/// selected session's sheet, O opens the frame of the Step it works on (else moves focus to its Focus line), Y copies the selected ended row's resume command (or the Focus line's CLI) and
/// E folds the recently ended. The selection is a key: a re-read keeps it on the same row and moves it to the neighbour when its row is gone, except while the pane shows that row.
/// </summary>
internal sealed partial class AgentsPageViewModel
{
    /// <summary>The key of the row the keys act on (a live row's ref, an ended row's key); null for none.</summary>
    public string? SelectedKey { get; private set => Set(ref field, value); }

    // The rows J / K walk: those drawn (a collapsed group's are not), then the ended rows while the fold is open.
    private List<(string Key, SessionRowViewModel? Live, EndedSessionViewModel? Ended)> Walk() =>
    [
        .. Groups.Where(g => g.IsExpanded).SelectMany(g => g.Rows).Select(r => (r.Ref, (SessionRowViewModel?)r, (EndedSessionViewModel?)null)),
        .. IsEndedExpanded ? Ended.Select(e => (e.Key, (SessionRowViewModel?)null, (EndedSessionViewModel?)e)) : [],
    ];

    private List<string> WalkKeys() => [.. Walk().Select(w => w.Key)];

    private SessionRowViewModel? SelectedLive => Walk().Where(w => string.Equals(w.Key, SelectedKey, StringComparison.Ordinal)).Select(w => w.Live).FirstOrDefault();

    private EndedSessionViewModel? SelectedEnded => Walk().Where(w => string.Equals(w.Key, SelectedKey, StringComparison.Ordinal)).Select(w => w.Ended).FirstOrDefault();

    /// <summary>Drops the selection (focus left the list and the sheet is closed): no row keeps its left bar.</summary>
    internal void ClearSelection()
    {
        if (SelectedKey is null)
        {
            return;
        }

        SelectedKey = null;
        Mark();
    }

    /// <summary>Selects a row by its key (focus arrived on it).</summary>
    /// <param name="key">The row's key.</param>
    /// <returns>True when such a row is drawn.</returns>
    internal bool Select(string key)
    {
        if (!Walk().Exists(w => string.Equals(w.Key, key, StringComparison.Ordinal)))
        {
            return false;
        }

        _ = DisarmStop(key);
        SelectedKey = key;
        Mark();
        FollowSelection();
        return true;
    }

    /// <summary>One single key on the page.</summary>
    /// <param name="key">J, K, Enter, O, Y or E.</param>
    /// <returns>True when the key was used.</returns>
    internal bool Press(string key) => key switch
    {
        "J" or "Down" => Move(1),
        "K" or "Up" => Move(-1),
        "E" => HasEnded && Toggled(),
        "Enter" or "O" => PressOnLive(key, SelectedLive),
        "X" => PressX(),
        "Esc" => CancelStop() || (IsTerminalOpen && Terminal.Route("Esc") == TerminalKeyRoute.Handled),
        "Y" => Copied(),
        "N" => NewAgent(),
        _ => NeedsKey(key),
    };

    // N opens the New agent form (agents spec §15.6); it writes nothing until Ctrl+Enter.
    private bool NewAgent()
    {
        NewAgentRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private bool Toggled()
    {
        ToggleEnded();
        return true;
    }

    // Enter opens the selected session's terminal view (its Transcript button opens the sheet); O jumps to its terminal (or copies the attach command) and keeps focus on the row (#3023).
    private bool PressOnLive(string key, SessionRowViewModel? row)
    {
        if (row is null)
        {
            return false;
        }

        if (string.Equals(key, "Enter", StringComparison.Ordinal))
        {
            OpenTerminal(row);
        }
        else
        {
            _ = JumpSelected(CancellationToken.None);
            RequestFocus(new AgentFocusEventArgs(row.Ref, toFocusLine: true, onlyIfLost: false));
        }

        return true;
    }

    // Y copies the selected ended row's resume command, or the selected live row's Focus CLI.
    private bool Copied()
    {
        if (SelectedLive is { } live)
        {
            _ = live.Focus.Copy(CancellationToken.None);
            return true;
        }

        if (SelectedEnded is { } ended)
        {
            _ = ended.Copy(CancellationToken.None);
            return true;
        }

        return false;
    }

    // From no row J goes to the first and K to the last; at either end the selection stays.
    private bool Move(int step)
    {
        var keys = WalkKeys();
        if (keys.Count == 0)
        {
            return false;
        }

        var at = keys.FindIndex(k => string.Equals(k, SelectedKey, StringComparison.Ordinal));
        var to = at >= 0 ? Math.Clamp(at + step, 0, keys.Count - 1) : (step > 0 ? 0 : keys.Count - 1);
        _ = DisarmStop(keys[to]);
        SelectedKey = keys[to];
        Mark();
        FollowSelection();
        RequestFocus(new AgentFocusEventArgs(keys[to], toFocusLine: false, onlyIfLost: false));
        return true;
    }

    // After a read: the selection stays on the same row (and asks for focus back if the re-read took it away with the old rows); when its
    // row is gone it moves to the row that followed it (the one before it at the end), never to the top.
    private void Reselect(IReadOnlyList<string> before)
    {
        if (SelectedKey is { } at)
        {
            var now = WalkKeys();
            if (!now.Contains(at, StringComparer.Ordinal))
            {
                SelectedKey = IsTerminalOpen && string.Equals(TerminalKey, at, StringComparison.Ordinal) ? EndedKeyOf(at, now) : Neighbour(at, before, now);
            }

            if (SelectedKey is { } still)
            {
                RequestFocus(new AgentFocusEventArgs(still, toFocusLine: false, onlyIfLost: true));
            }
        }

        Mark();
    }

    private static string? Neighbour(string at, IReadOnlyList<string> before, List<string> now)
    {
        var i = before.ToList().FindIndex(k => string.Equals(k, at, StringComparison.Ordinal));
        return i < 0 ? null : before.Skip(i + 1).FirstOrDefault(now.Contains) ?? before.Take(i).Reverse().FirstOrDefault(now.Contains);
    }

    // The pane still shows the session that ended, so no session that runs may take the highlight (#6513): it goes to the ended row when that one is drawn, else to no row.
    private static string? EndedKeyOf(string reference, List<string> now)
    {
        var key = "ended/" + reference;
        return now.Contains(key, StringComparer.Ordinal) ? key : null;
    }

    private void Mark()
    {
        foreach (var (key, live, ended) in Walk())
        {
            var selected = string.Equals(key, SelectedKey, StringComparison.Ordinal);
            live?.IsSelected = selected;
            ended?.IsSelected = selected;
        }
    }
}
