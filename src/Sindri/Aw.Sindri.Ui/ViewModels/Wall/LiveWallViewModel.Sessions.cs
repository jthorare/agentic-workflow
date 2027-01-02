using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>Session synchronization and pinned-slot stability for <see cref="LiveWallViewModel"/> (boards spec PR 12).</summary>
internal sealed partial class LiveWallViewModel
{
    /// <summary>
    /// Refreshes the Wall's live panes from `/sindri/agents`. <paramref name="running"/> is every live session, on this board or not.
    /// - Existing panes keep their pinned slot numbers in place (never reordering live while typing).
    /// - On initial load (`!_initialSorted`), `Waiting first` places `asking` sessions at slots 1..K.
    /// - Opens live WebSockets for up to <see cref="MaxLiveStreams"/> (12) panes while Wall is shown.
    /// </summary>
    internal void SyncSessions(IReadOnlyList<SessionRowView> sessions, Uri? apiUrl, int running = 0)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        (EmptyTitle, EmptyText) = running > 0
            ? (Labels.WallElsewhereTitle(running), Labels.WallElsewhereText)
            : (Labels.WallEmptyTitle, Labels.WallEmptyText);
        _apiUrl = apiUrl;
        var byRef = sessions.ToDictionary(static s => s.Ref, StringComparer.Ordinal);
        RemoveEnded(byRef);
        UpdateAndAppend(sessions);

        if (!_initialSorted && Panes.Count > 0)
        {
            SortNow();
        }
        else
        {
            RebuildVisible();
        }

        if (IsShown)
        {
            ConnectUpToCap();
        }
    }

    /// <summary>The heading of the Wall with no pane.</summary>
    public string EmptyTitle { get; private set => Set(ref field, value); } = Labels.WallEmptyTitle;

    /// <summary>The advice under <see cref="EmptyTitle"/>.</summary>
    public string EmptyText { get; private set => Set(ref field, value); } = Labels.WallEmptyText;

    private void RemoveEnded(Dictionary<string, SessionRowView> byRef)
    {
        for (var i = Panes.Count - 1; i >= 0; i--)
        {
            if (byRef.ContainsKey(Panes[i].SessionRef))
            {
                continue;
            }

            var gone = Panes[i];
            if (ReferenceEquals(ZoomedPane, gone))
            {
                SetZoomed(pane: null);
            }

            if (ReferenceEquals(ActivePane, gone))
            {
                ActivePane = null;
            }

            gone.Dispose();
            Panes.RemoveAt(i);
        }
    }

    private void UpdateAndAppend(IReadOnlyList<SessionRowView> sessions)
    {
        var existing = Panes.ToDictionary(static p => p.SessionRef, StringComparer.Ordinal);
        var nextSlot = Panes.Count == 0 ? 1 : Panes.Max(static p => p.SlotNumber) + 1;
        foreach (var row in sessions)
        {
            if (existing.TryGetValue(row.Ref, out var card))
            {
                card.Apply(row);
            }
            else
            {
                var added = new WallPaneCardViewModel(row, nextSlot++, _clock, _isMac, _connector, FocusRexBlock, FocusRexSession);
                Panes.Add(added);
            }
        }
    }

    private void RebuildVisible()
    {
        // why: a pane taken out and put back gets a new view, and the old one takes the keyboard with it (issue 7082)
        Patch.To(VisiblePanes, [.. Panes.Where(MatchesFilter)]);
        RefillRows();

        if (ActivePane is null || !VisiblePanes.Contains(ActivePane))
        {
            var first = VisiblePanes.FirstOrDefault();
            if (first is not null)
            {
                Activate(first, bringIntoView: false);
            }
            else
            {
                ActivePane = null;
            }
        }

        if (IsShown)
        {
            ConnectUpToCap();
        }

        Changed(
            nameof(HasFilter),
            nameof(ShowsEmpty),
            nameof(ShowsFilterEmpty),
            nameof(ShowsGrid),
            nameof(ShowsColumns),
            nameof(CanSyncToRex),
            nameof(SyncToRexTip),
            nameof(SummaryText));
    }

    private bool MatchesFilter(WallPaneCardViewModel pane)
    {
        if (WaitingOnly && !pane.IsWaiting)
        {
            return false;
        }

        if (FilterText.Length == 0)
        {
            return true;
        }

        var q = FilterText.Trim();
        return pane.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
            || pane.ProviderBadge.Contains(q, StringComparison.OrdinalIgnoreCase)
            || pane.SessionRef.Contains(q, StringComparison.OrdinalIgnoreCase)
            || (pane.Repo?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private void ConnectUpToCap()
    {
        var visible = VisiblePanes.ToHashSet();
        foreach (var hidden in Panes)
        {
            if (!visible.Contains(hidden))
            {
                hidden.Disconnect();
            }
        }

        var open = 0;
        foreach (var pane in VisiblePanes)
        {
            if (pane.CanStream && open < MaxLiveStreams)
            {
                pane.Connect(_apiUrl);
                open++;
            }
            else
            {
                pane.Disconnect();
            }
        }
    }

    private void DisconnectAll()
    {
        foreach (var pane in Panes)
        {
            pane.Disconnect();
        }
    }

    // Null when Rex showed it, else what to tell the owner.
    private async Task<string?> FocusRexBlock(string block, CancellationToken cancellationToken)
    {
        if (_apiUrl is not { } url)
        {
            return Labels.SindriNotRunningForRex;
        }

        var result = await _api.FocusRex(url, block, cancellationToken).ConfigureAwait(true);
        return result.IsError ? Labels.BoardRexFailed(result.Error) : null;
    }

    private async Task<string?> FocusRexSession(string session, CancellationToken cancellationToken)
    {
        if (_apiUrl is not { } url)
        {
            return Labels.SindriNotRunningForRex;
        }

        var result = await _api.FocusRexSession(url, session, cancellationToken).ConfigureAwait(true);
        return result.IsError ? Labels.BoardRexFailed(result.Error) : null;
    }
}
