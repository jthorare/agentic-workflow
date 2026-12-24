using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Mate;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The shell's Centralized Mate drawer (<see cref="ShellViewModel"/>, continued; Boards PR 8).</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Mate's drawer: Cmd+Shift+M (Ctrl+Shift+M elsewhere) opens and closes it over any page.</summary>
    public MateDrawerViewModel Mate { get; private set; }

    [MemberNotNull(nameof(Mate))]
    private void InitMate(WindowPorts ports) => Mate = new MateDrawerViewModel(_api, Health.ApiUrl, ports.Terminal);

    /// <summary>Cmd+Shift+M: opens the drawer or closes it. Over a stopped Sindri the drawer opens and says so; nothing while the shell's chrome is hidden.</summary>
    /// <returns>True when the chord was used.</returns>
    internal bool PressMate()
    {
        if (!IsChromeVisible)
        {
            return false;
        }

        Mate.Toggle();
        return true;
    }
}
