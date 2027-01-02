using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The shell window's Escape key (<see cref="ShellView"/>, continued): what Esc closes, in order.</summary>
internal sealed partial class ShellView
{
    // Esc closes the sheet when it shows, or Settings over the Not running card (focus then goes from its hidden control
    // to the page region); otherwise it does nothing here. A sheet hidden while Sindri isn't running stays open, so the
    // keypress isn't spent on what the user can't see and the sheet is back when Sindri is.
    private bool Escape()
    {
        // Esc belongs to the Mate's terminal while its drawer is open; the drawer closes with its key or its button
        if (Shell is not { } shell || shell.Mate.IsOpen)
        {
            return false;
        }

        if (EscapeAnyLayer(shell))
        {
            return true;
        }

        if (!shell.LeaveSettings())
        {
            return false;
        }

        Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Loaded);
        return true;
    }

    private bool EscapeAnyLayer(ShellViewModel shell) =>
        EscapeOverlay(shell) || EscapeNewAgent(shell) || EscapeExtraUsage(shell) || EscapeItemLayer(shell)
        || EscapeReviewPage(shell) || EscapeTodoPanel(shell) || EscapeSheetOrInbox(shell)
        || EscapeWorkshop(shell);

    // The New agent form closes and keeps what was typed (agents spec §15.4).
    private static bool EscapeNewAgent(ShellViewModel shell)
    {
        if (!shell.NewAgent.IsOpen)
        {
            return false;
        }

        shell.NewAgent.Close();
        return true;
    }

    // The tour, then the palette, then the ? sheet, then the quick-add box, then the Todo panel's link list (todo spec §3.3).
    private static bool EscapeOverlay(ShellViewModel shell)
    {
        if (shell.Tour.IsOpen)
        {
            shell.Tour.Close();
        }
        else if (shell.Palette.IsOpen)
        {
            shell.Palette.Close();
        }
        else if (shell.Shortcuts.IsOpen)
        {
            shell.Shortcuts.Close();
        }
        else if (shell.QuickAdd.IsOpen)
        {
            shell.QuickAdd.Close();
        }
        else if (shell.IsHomeShown && shell.Todo.LinkList.Close())
        {
            return true;   // the Todo panel's link list: the innermost layer there is (todo spec §3.3)
        }
        else
        {
            return false;
        }

        return true;
    }

    // Esc leaves a review page as its Back button does, or unzooms a zoomed Wall pane.
    private static bool EscapeReviewPage(ShellViewModel shell)
    {
        if (shell.IsReviewPageShown && !shell.IsSheetOpen)
        {
            shell.LeaveReviewPage();
            return true;
        }

        if (shell.IsWallShown && shell.Wall.IsZoomed && !shell.IsSheetOpen)
        {
            _ = shell.Wall.ToggleZoom();
            return true;
        }

        return false;
    }

    // Esc on the Workshop leaves fault marking or its form first; otherwise leaves "Try it" back to the card (issue 7050).
    private static bool EscapeWorkshop(ShellViewModel shell)
    {
        if (!shell.IsWorkshop || shell.IsSheetOpen)
        {
            return false;
        }

        if (shell.Workshop.Marking is { IsMarking: true } marking)
        {
            marking.Leave();
            return true;
        }

        if (shell.Workshop.Marking is { IsOpen: true } open)
        {
            open.Dismiss();
            return true;
        }

        if (shell.Workshop.TryIt is { IsOpen: true } trying)
        {
            trying.Back();
            return true;
        }

        return false;
    }
}
