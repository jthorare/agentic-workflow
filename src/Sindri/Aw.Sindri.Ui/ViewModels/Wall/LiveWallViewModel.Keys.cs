namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>Keyboard chords, slot jumping, stepping, zoom/unzoom, and PTY focus escape for <see cref="LiveWallViewModel"/> (boards spec PR 12).</summary>
internal sealed partial class LiveWallViewModel
{
    /// <summary>Handles a normalized Wall keyboard chord (`Cmd+1..9`, `Cmd+Shift+[/]`, `Cmd+Shift+Enter`, `Cmd+Shift+L`, `F6`).</summary>
    internal bool HandleChord(string key)
    {
        var action = WallKeyRouter.Route(key, _isMac);
        switch (action.Kind)
        {
            case WallKeyKind.JumpSlot:
                return JumpToSlot(action.Slot);
            case WallKeyKind.StepPrev:
                return StepPane(-1);
            case WallKeyKind.StepNext:
                return StepPane(1);
            case WallKeyKind.ToggleZoom:
                return ToggleZoom();
            case WallKeyKind.EscapePaneFocus:
                EscapePaneFocus();
                return true;
            case WallKeyKind.None:
            default:
                return false;
        }
    }

    /// <summary>`Cmd+1..9` / `Ctrl+1..9`: focuses pinned slot 1..9 and requests `BringIntoView()`.</summary>
    internal bool JumpToSlot(int slot)
    {
        var target = VisiblePanes.FirstOrDefault(p => p.SlotNumber == slot);
        if (target is null)
        {
            return false;
        }

        Activate(target, bringIntoView: true);
        if (IsZoomed)
        {
            SetZoomed(target);
        }

        return true;
    }

    /// <summary>`Cmd+Shift+[/]` / `Ctrl+Alt+PageUp/Down`: steps to previous/next visible pane.</summary>
    internal bool StepPane(int delta)
    {
        if (VisiblePanes.Count == 0)
        {
            return false;
        }

        var index = ActivePane is null ? -1 : VisiblePanes.IndexOf(ActivePane);
        var next = index < 0 ? 0 : (index + delta + VisiblePanes.Count) % VisiblePanes.Count;
        var target = VisiblePanes[next];
        Activate(target, bringIntoView: true);
        if (IsZoomed)
        {
            SetZoomed(target);
        }

        return true;
    }

    /// <summary>`Cmd+Shift+Enter` / `Ctrl+Shift+Enter`: zooms active pane or unzooms and restores prior focus.</summary>
    internal bool ToggleZoom()
    {
        if (ZoomedPane is not null)
        {
            var restore = Panes.FirstOrDefault(p => string.Equals(p.SessionRef, _preZoomActiveRef, StringComparison.Ordinal)) ?? ZoomedPane;
            SetZoomed(pane: null);
            Activate(restore, bringIntoView: true);
            RestoreFocusRequested?.Invoke(this, new WallPaneEventArgs(restore));
            return true;
        }

        var target = ActivePane ?? VisiblePanes.FirstOrDefault();
        if (target is null)
        {
            return false;
        }

        _preZoomActiveRef = target.SessionRef;
        Activate(target, bringIntoView: false);
        SetZoomed(target);
        return true;
    }

    /// <summary>`Cmd+Shift+L` / `F6`: releases terminal PTY focus back to pane header / Wall toolbar.</summary>
    internal void EscapePaneFocus()
    {
        foreach (var pane in Panes)
        {
            pane.Terminal.ClickList();
        }

        EscapeFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Activates one pane card (called on click or keyboard jump).</summary>
    internal void Activate(WallPaneCardViewModel pane, bool bringIntoView = false)
    {
        ArgumentNullException.ThrowIfNull(pane);
        foreach (var item in Panes)
        {
            item.IsActive = ReferenceEquals(item, pane);
        }

        ActivePane = pane;
        if (bringIntoView)
        {
            BringIntoViewRequested?.Invoke(this, new WallPaneEventArgs(pane));
        }
    }
}
