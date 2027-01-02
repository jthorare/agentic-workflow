using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Mate;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The shell's Centralized Mate drawer (<see cref="ShellViewModel"/>, continued; Boards PR 8).</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Mate's drawer: Cmd+Shift+M (Ctrl+Shift+M elsewhere) opens and closes it beside any page.</summary>
    public MateDrawerViewModel Mate { get; private set; }

    [MemberNotNull(nameof(Mate))]
    private void InitMate(WindowPorts ports) => Mate = new MateDrawerViewModel(_api, Health.ApiUrl, ports.Terminal);

    /// <summary>Cmd+Shift+M: opens the drawer or closes it. Over a stopped Sindri the drawer opens and says so; nothing while the shell's chrome is hidden or the tour covers it.</summary>
    /// <returns>True when the chord was used.</returns>
    internal bool PressMate()
    {
        if (!IsChromeVisible || Tour.IsOpen)   // the macOS menu item comes here without the window's key handler (#6111)
        {
            return false;
        }

        Mate.Toggle();
        return true;
    }
}
