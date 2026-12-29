using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: StartView.axaml places it, which the analyzer cannot see
/// <summary>A switch whose spoken name tells its state. Avalonia raises no event for a changed <c>AutomationProperties.Name</c>, as for <see cref="TabButton"/>.</summary>
internal sealed class NamedSwitch : ToggleSwitch
#pragma warning restore MA0182
{
    protected override Type StyleKeyOverride => typeof(ToggleSwitch);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AutomationProperties.NameProperty)
        {
            ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, change.OldValue, change.NewValue);
        }
    }
}
