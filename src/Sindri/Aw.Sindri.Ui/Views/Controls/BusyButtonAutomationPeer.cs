using Avalonia.Automation;
using Avalonia.Automation.Peers;

namespace Aw.Sindri.Ui.Views.Controls;

/// <summary>A <see cref="BusyButton"/>'s name ends in "busy" while its work runs: the one change macOS and Linux readers both hear.</summary>
internal sealed class BusyButtonAutomationPeer(BusyButton owner) : ButtonAutomationPeer(owner)
{
    public void RaiseBusyChanged()
    {
        var name = base.GetNameCore() ?? string.Empty;
        var busy = Busy(name);
        var (before, after) = owner.IsBusy ? (name, busy) : (busy, name);
        RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, after);
    }

    protected override string? GetNameCore() => owner.IsBusy ? Busy(base.GetNameCore()) : base.GetNameCore();

    private static string Busy(string? name) => $"{name}, busy";
}
