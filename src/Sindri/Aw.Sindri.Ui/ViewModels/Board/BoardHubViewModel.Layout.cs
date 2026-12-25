using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The Board | List | Wall switcher (<see cref="BoardHubViewModel"/>, continued): rollback flags, remembered pick, and tab keys.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Reads the rollback flags and the remembered Work layout pick.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when they are applied.</returns>
    internal async Task Restore(CancellationToken cancellationToken)
    {
        UiPreferences stored;
        try
        {
            stored = await _preferences.Load(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;   // the defaults stand: switcher on, list picked
        }

        IsEnabled = stored.BoardHubEnabled;
        IsWallEnabled = stored.WallViewEnabled;
        _layout = ResolveLayout(stored.WorkLayout);
        RestoreProjectGroups(stored.BoardGroups);
        Changed(_layoutProperties);
    }

    /// <summary>Picks Board or List on the switcher and remembers it. With the board flag off, Board is ignored.</summary>
    /// <param name="board">True for the board, false for the list.</param>
    internal void Choose(bool board)
    {
        if (board && !IsEnabled)
        {
            return;
        }

        ChooseLayout(board ? UiPreferences.BoardLayout : UiPreferences.ListLayout);
    }

    /// <summary>Picks the Live Wall segment (boards spec PR 12). With <see cref="IsWallEnabled"/> off, does nothing.</summary>
    internal void ChooseWall()
    {
        if (!IsWallEnabled)
        {
            return;
        }

        ChooseLayout(UiPreferences.WallLayout);
    }

    /// <summary>Picks one of Board, List, or Wall if enabled and persists it.</summary>
    internal void ChooseLayout(string layout)
    {
        var resolved = ResolveLayout(layout);
        if (string.Equals(_layout, resolved, StringComparison.Ordinal))
        {
            return;
        }

        _layout = resolved;
        Changed(_layoutProperties);
        _ = _preferences.Update(p => p with { WorkLayout = resolved });
    }

    /// <summary>`V`: flips between Board and List (preserving Board hub shortcut contract).</summary>
    internal void Toggle() => Choose(!IsBoard);

    /// <summary>A key on the switcher: Left and Right move across enabled tabs (Board | List | Wall), Home to first, End to last.</summary>
    /// <param name="key">Left, Right, Home or End.</param>
    /// <returns>True when it is a switcher key.</returns>
    internal bool MoveTab(string key)
    {
        var tabs = EnabledTabs();
        if (tabs.Count <= 1)
        {
            return false;
        }

        var current = Math.Max(0, tabs.IndexOf(_layout));
        switch (key)
        {
            case "Left":
                ChooseLayout(tabs[(current - 1 + tabs.Count) % tabs.Count]);
                return true;
            case "Right":
                ChooseLayout(tabs[(current + 1) % tabs.Count]);
                return true;
            case "Home":
                ChooseLayout(tabs[0]);
                return true;
            case "End":
                ChooseLayout(tabs[^1]);
                return true;
            default:
                return false;
        }
    }

    private List<string> EnabledTabs()
    {
        var tabs = new List<string>(3);
        if (IsEnabled)
        {
            tabs.Add(UiPreferences.BoardLayout);
        }

        tabs.Add(UiPreferences.ListLayout);
        if (IsWallEnabled)
        {
            tabs.Add(UiPreferences.WallLayout);
        }

        return tabs;
    }

    private string ResolveLayout(string layout) =>
        IsEnabled && string.Equals(layout, UiPreferences.BoardLayout, StringComparison.Ordinal) ? UiPreferences.BoardLayout
        : IsWallEnabled && string.Equals(layout, UiPreferences.WallLayout, StringComparison.Ordinal) ? UiPreferences.WallLayout
        : UiPreferences.ListLayout;
}
