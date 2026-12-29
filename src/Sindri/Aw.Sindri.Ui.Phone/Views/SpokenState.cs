using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A control that stays on tells its state in its spoken name. Avalonia raises no event for a changed <c>AutomationProperties.Name</c>, as for <see cref="TabButton"/>.</summary>
internal static class SpokenState
{
    /// <summary>Names the control anew when its words or its state change, and tells a screen reader of the new name.</summary>
    internal static void Follow(ToggleButton control, AvaloniaPropertyChangedEventArgs change, StyledProperty<string?> says)
    {
        if ((change.Property == says || change.Property == ToggleButton.IsCheckedProperty) && control.GetValue(says) is { } words)
        {
            AutomationProperties.SetName(control, words + (control.IsChecked is true ? ", on" : ", off"));
        }
        else if (change.Property == AutomationProperties.NameProperty)
        {
            ControlAutomationPeer.FromElement(control)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, change.OldValue, change.NewValue);
        }
    }
}
