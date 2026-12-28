using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: ConnectingView.axaml uses it, which the analyzer cannot see
/// <summary>Holds the room of what comes later: what is inside is measured, never drawn or touched, and a screen reader finds nothing there.</summary>
internal sealed class Unseen : Decorator
#pragma warning restore MA0182
{
    public Unseen()
    {
        Opacity = 0;
        IsHitTestVisible = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Nothing(this);

    private sealed class Nothing(Control owner) : ControlAutomationPeer(owner)
    {
        protected override IReadOnlyList<AutomationPeer> GetChildrenCore() => [];

        protected override bool IsContentElementCore() => false;

        protected override bool IsControlElementCore() => false;
    }
}
