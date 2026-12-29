using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// An <see cref="Expander"/> whose spoken name tells whether it is open. The name is set on the button inside its template, which is what VoiceOver
/// focuses, and it is told there: Avalonia raises no event for a changed <c>AutomationProperties.Name</c>, as for <see cref="TabButton"/>.
/// </summary>
internal sealed class NamedExpander : Expander
#pragma warning restore MA0182
{
    private ToggleButton? _button;

    protected override Type StyleKeyOverride => typeof(Expander);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _button = e.NameScope.Find<ToggleButton>("ExpanderHeader");
        Say();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsExpandedProperty || change.Property == HeaderProperty)
        {
            Say();
        }
    }

    private void Say()
    {
        if (_button is not { } button || Header is not string words)
        {
            return;
        }

        var before = AutomationProperties.GetName(button);
        var now = OpenState.Spoken(words, IsExpanded);
        AutomationProperties.SetName(button, now);
        ControlAutomationPeer.FromElement(button)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, now);
    }
}
