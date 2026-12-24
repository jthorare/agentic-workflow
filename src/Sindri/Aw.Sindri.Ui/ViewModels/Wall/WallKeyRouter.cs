namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>
/// Collision-free keyboard chord router for Work -&gt; Wall (boards spec PR 12):
/// - Cmd+1..9 (macOS) / Ctrl+1..9 (Linux/Win): jump to pinned slot 1..9
/// - Cmd+Shift+[ / Cmd+Shift+] (macOS) / Ctrl+Alt+PageUp / Ctrl+Alt+PageDown (Linux/Win): step prev/next pane (never collides with Cmd+Alt+Left/Right RegionStep)
/// - Cmd+` / Cmd+Shift+` (macOS) / Ctrl+` / Ctrl+Shift+` (Linux/Win): step next/prev pane (Avalonia names the key OemTilde)
/// - Cmd+Shift+Enter (macOS) / Ctrl+Shift+Enter (Linux/Win): zoom/unzoom active pane (never collides with Cmd+Shift+Z Redo)
/// - Cmd+Shift+L (macOS) / Ctrl+Shift+L (Linux/Win) and F6 / Shift+F6: escape terminal PTY focus (WCAG 2.1.2)
/// </summary>
internal static class WallKeyRouter
{
    /// <summary>Maps a normalized key chord string (from <c lang="text">TerminalKeyNames.From</c>) to a Wall action.</summary>
    internal static WallKeyAction Route(string key, bool isMac)
    {
        if (string.IsNullOrEmpty(key))
        {
            return WallKeyAction.None;
        }

        if (ParseSlot(key, isMac) is { } slot)
        {
            return new WallKeyAction(WallKeyKind.JumpSlot, slot);
        }

        return isMac ? RouteMac(key) : RouteOther(key);
    }

    private static WallKeyAction RouteMac(string key) => key switch
    {
        "Cmd+Shift+OemOpenBrackets" or "Cmd+Shift+[" => new(WallKeyKind.StepPrev),
        "Cmd+Shift+OemCloseBrackets" or "Cmd+Shift+]" => new(WallKeyKind.StepNext),
        "Cmd+OemTilde" => new(WallKeyKind.StepNext),
        "Cmd+Shift+OemTilde" => new(WallKeyKind.StepPrev),
        "Cmd+Shift+Enter" => new(WallKeyKind.ToggleZoom),
        "Cmd+Shift+L" or "F6" or "Shift+F6" => new(WallKeyKind.EscapePaneFocus),
        _ => WallKeyAction.None,
    };

    private static WallKeyAction RouteOther(string key) => key switch
    {
        "Ctrl+Alt+PageUp" => new(WallKeyKind.StepPrev),
        "Ctrl+Alt+PageDown" => new(WallKeyKind.StepNext),
        "Ctrl+OemTilde" => new(WallKeyKind.StepNext),
        "Ctrl+Shift+OemTilde" => new(WallKeyKind.StepPrev),
        "Ctrl+Shift+Enter" => new(WallKeyKind.ToggleZoom),
        "Ctrl+Shift+L" or "F6" or "Shift+F6" => new(WallKeyKind.EscapePaneFocus),
        _ => WallKeyAction.None,
    };

    private static int? ParseSlot(string key, bool isMac)
    {
        var prefix = isMac ? "Cmd+" : "Ctrl+";
        if (!key.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var tail = key[prefix.Length..];
        return tail switch
        {
            "D1" or "NumPad1" or "1" => 1,
            "D2" or "NumPad2" or "2" => 2,
            "D3" or "NumPad3" or "3" => 3,
            "D4" or "NumPad4" or "4" => 4,
            "D5" or "NumPad5" or "5" => 5,
            "D6" or "NumPad6" or "6" => 6,
            "D7" or "NumPad7" or "7" => 7,
            "D8" or "NumPad8" or "8" => 8,
            "D9" or "NumPad9" or "9" => 9,
            _ => null,
        };
    }
}
