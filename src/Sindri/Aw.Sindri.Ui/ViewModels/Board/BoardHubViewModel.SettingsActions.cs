using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Board Settings and Stage-to-Workflow Bindings actions (<see cref="BoardHubViewModel"/>, continued; issue 5524).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Toggles the right-side Board Settings panel, loading bindings and available workflows when opening.</summary>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>A task that completes when settings state has loaded.</returns>
    internal Task ToggleSettingsAsync(CancellationToken cancellationToken) =>
        IsSettingsOpen ? CloseSettingsTask() : OpenSettingsAsync(cancellationToken);

    /// <summary>Opens the right-side Board Settings panel (closing any open Card Detail panel) and loads live bindings and workflows.</summary>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>A task that completes when live bindings and workflows have been read.</returns>
    internal async Task OpenSettingsAsync(CancellationToken cancellationToken)
    {
        CloseDetail();
        IsArchiveConfirming = false;
        SettingsError = string.Empty;
        SettingsStatus = string.Empty;
        EnsureDraftDefaults();
        IsSettingsOpen = true;
        OnChanged(nameof(CanArchiveBoard));
        if (_url is not { } url)
        {
            return;
        }

        if (_board is { Length: > 0 } boardId)
        {
            await LoadBoardBindingsAsync(url, boardId, _asked, cancellationToken).ConfigureAwait(true);
        }

        await LoadAvailableWorkflowsAsync(url, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Closes the right-side Board Settings panel.</summary>
    internal void CloseSettings()
    {
        IsArchiveConfirming = false;
        IsSettingsOpen = false;
    }

    /// <summary>Persists the board's Auto-move toggle via POST /sindri/boards/{board}/settings.</summary>
    /// <param name="enabled">Desired auto-move state.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the update finishes.</returns>
    internal async Task SetAutoMoveAsync(bool enabled, CancellationToken cancellationToken)
    {
        if (_updatingAutoMove || _board is not { } boardId || _url is not { } url)
        {
            return;
        }

        _updatingAutoMove = true;
        SettingsError = string.Empty;
        SettingsStatus = string.Empty;
        try
        {
            var updated = await _api.SetBoardSettings(url, boardId, enabled, cancellationToken).ConfigureAwait(true);
            if (updated.IsError)
            {
                SettingsError = Labels.BoardActionFailed("update auto-move", updated.Error);
                return;
            }

            BoardAutoMove = updated.Value.Board?.AutoMove ?? enabled;
            SettingsStatus = BoardAutoMove ? "Auto-move enabled." : "Auto-move disabled.";
        }
        finally
        {
            _updatingAutoMove = false;
        }
    }

    /// <summary>Saves a stage-to-workflow binding via POST /sindri/boards/{board}/bindings and refreshes column badges.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the binding is saved.</returns>
    internal async Task SaveBindingAsync(CancellationToken cancellationToken)
    {
        var column = BoardText.Clean(DraftColumn);
        var slug = BoardText.Clean(DraftWorkflowSlug);
        if (_savingBinding || column.Length == 0 || slug.Length == 0 || _board is not { } boardId || _url is not { } url)
        {
            return;
        }

        _savingBinding = true;
        OnChanged(nameof(CanSaveBinding));
        SettingsError = string.Empty;
        SettingsStatus = string.Empty;
        try
        {
            var eventKind = string.Equals(DraftTrigger, Labels.BoardTriggerExit, StringComparison.Ordinal) ? "exit" : "enter";
            var outcome = !string.IsNullOrWhiteSpace(DraftOutcomeColumn)
                && !string.Equals(DraftOutcomeColumn, Labels.BoardSettingsNoOutcome, StringComparison.Ordinal)
                ? DraftOutcomeColumn
                : null;
            var body = new SaveBoardBindingBody(column, eventKind, slug, OutcomeDestination: outcome);
            var saved = await _api.SaveBoardBinding(url, boardId, body, cancellationToken).ConfigureAwait(true);
            if (saved.IsError)
            {
                SettingsError = Labels.BoardActionFailed("save the binding", saved.Error);
                return;
            }

            SettingsStatus = $"Bound {slug} to {column} ({DraftTrigger.ToLowerInvariant()}).";
            DraftWorkflowSlug = string.Empty;
            SelectedWorkflowSlug = null;
            await LoadBoardBindingsAsync(url, boardId, _asked, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _savingBinding = false;
            OnChanged(nameof(CanSaveBinding));
        }
    }

    /// <summary>Toggles a binding between Active and Paused via POST /sindri/boards/{board}/bindings/{id}/state.</summary>
    /// <param name="item">The binding row to toggle.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when state has been updated.</returns>
    internal async Task ToggleBindingPausedAsync(BoardBindingItemViewModel item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_board is not { } boardId || _url is not { } url || !_updatingBindings.Add(item.Id))
        {
            return;
        }

        SettingsError = string.Empty;
        SettingsStatus = string.Empty;
        try
        {
            var nextPaused = !item.Paused;
            var updated = await _api.SetBoardBindingState(url, boardId, item.Id, new SetBoardBindingStateBody(nextPaused, Disabled: false), cancellationToken).ConfigureAwait(true);
            if (updated.IsError)
            {
                SettingsError = Labels.BoardActionFailed(nextPaused ? "pause the binding" : "resume the binding", updated.Error);
                return;
            }

            SettingsStatus = nextPaused ? $"Paused {item.Workflow} on {item.Column}." : $"Resumed {item.Workflow} on {item.Column}.";
            await LoadBoardBindingsAsync(url, boardId, _asked, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _ = _updatingBindings.Remove(item.Id);
        }
    }

    /// <summary>Disables (removes) a binding via POST /sindri/boards/{board}/bindings/{id}/state.</summary>
    /// <param name="item">The binding row to remove.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the binding has been removed.</returns>
    internal async Task RemoveBindingAsync(BoardBindingItemViewModel item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_board is not { } boardId || _url is not { } url || !_updatingBindings.Add(item.Id))
        {
            return;
        }

        SettingsError = string.Empty;
        SettingsStatus = string.Empty;
        try
        {
            var removed = await _api.SetBoardBindingState(url, boardId, item.Id, new SetBoardBindingStateBody(Paused: false, Disabled: true), cancellationToken).ConfigureAwait(true);
            if (removed.IsError)
            {
                SettingsError = Labels.BoardActionFailed("remove the binding", removed.Error);
                return;
            }

            SettingsStatus = $"Removed {item.Workflow} from {item.Column}.";
            await LoadBoardBindingsAsync(url, boardId, _asked, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _ = _updatingBindings.Remove(item.Id);
        }
    }

    private Task CloseSettingsTask()
    {
        CloseSettings();
        return Task.CompletedTask;
    }

    private async Task LoadBoardBindingsAsync(Uri url, string boardId, int asked, CancellationToken cancellationToken)
    {
        var listed = await _api.ListBoardBindings(url, boardId, cancellationToken).ConfigureAwait(true);
        ApplyLoadedBindings(boardId, asked, listed);
    }

    private void ApplyLoadedBindings(string boardId, int asked, Result<BoardBindingsListView> listed)
    {
        if (asked < _bound || !string.Equals(_board, boardId, StringComparison.Ordinal))
        {
            return;
        }

        if (listed.IsError)
        {
            if (IsSettingsOpen)
            {
                SettingsError = Labels.BoardActionFailed("read stage workflows", listed.Error);
            }

            return;
        }

        _bound = asked;
        // why: the server answers the rules with skills apart; the board keeps one list, and ApplyBindings takes them out again
        IReadOnlyList<BoardBindingRowView> rows = [.. listed.Value.Bindings ?? [], .. listed.Value.SkillRules ?? []];
        _bindingsCache[boardId] = rows;
        BoardAutoMove = listed.Value.AutoMove;
        _circles = listed.Value.Circles ?? [];
        ApplyBindings(rows);
        Changed(nameof(BindingCircles), nameof(HasBindingCircles));
    }

    private async Task LoadAvailableWorkflowsAsync(Uri url, CancellationToken cancellationToken)
    {
        var listed = await _api.Workflows(url, cancellationToken).ConfigureAwait(true);
        if (listed.IsError)
        {
            return;
        }

        ApplyWorkflowList(listed.Value.Workflows ?? []);
    }

    private void ApplyBindings(IReadOnlyList<BoardBindingRowView> rows)
    {
        rows = TakeSkillRules(rows);
        if (rows.Count == _rawBindings.Count && rows.Zip(_rawBindings).All(static p => p.First.Same(p.Second)))
        {
            return;
        }

        _rawBindings = rows;
        var visible = rows.Where(static b => !b.Disabled).Select(static b => new BoardBindingItemViewModel(b)).ToList();
        Patch.To(Bindings, visible);
        ApplyColumnBadges();
        RefreshCardQuickActions();
        Changed(nameof(HasBindings), nameof(ShowsNoBindings), nameof(ActiveBindingsCount), nameof(WorkflowsButtonText));
    }

    // InputMap is a dictionary, which records compare by reference; a changed one comes with a new Revision

    private void ApplyColumnBadges()
    {
        foreach (var col in Columns)
        {
            col.SetWorkflowBadges(_rawBindings);
        }
    }

    private void SyncOutcomeChoices()
    {
        List<string> choices = [Labels.BoardSettingsNoOutcome, .. AvailableColumns];
        Patch.To(OutcomeColumnChoices, choices);
        EnsureDraftDefaults();
    }

    private void EnsureDraftDefaults()
    {
        if (AvailableColumns.Count > 0 && (string.IsNullOrWhiteSpace(DraftColumn) || !AvailableColumns.Any(c => string.Equals(c, DraftColumn, StringComparison.Ordinal))))
        {
            DraftColumn = AvailableColumns.FirstOrDefault(static c => string.Equals(c, "In Progress", StringComparison.OrdinalIgnoreCase)) ?? AvailableColumns[0];
        }

        if (string.IsNullOrWhiteSpace(DraftOutcomeColumn) || !OutcomeColumnChoices.Any(c => string.Equals(c, DraftOutcomeColumn, StringComparison.Ordinal)))
        {
            DraftOutcomeColumn = Labels.BoardSettingsNoOutcome;
        }
    }

    private void ClearSettings()
    {
        IsSettingsOpen = false;
        _circles = [];
        IsArchiveConfirming = false;
        BoardAutoMove = false;
        _rawBindings = TakeSkillRules([]);
        Bindings.Clear();
        OutcomeColumnChoices.Clear();
        OutcomeColumnChoices.Add(Labels.BoardSettingsNoOutcome);
        DraftColumn = null;
        DraftOutcomeColumn = Labels.BoardSettingsNoOutcome;
        DraftWorkflowSlug = string.Empty;
        SelectedWorkflowSlug = null;
        SettingsError = string.Empty;
        SettingsStatus = string.Empty;
        Changed(nameof(HasBindings), nameof(ShowsNoBindings), nameof(ActiveBindingsCount), nameof(WorkflowsButtonText), nameof(CanSaveBinding));
    }
}
