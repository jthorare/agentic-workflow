using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A text box that VoiceOver does not hear twice: a placeholder that its name already holds is not its hint too.</summary>
internal class SpokenBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(SpokenBox owner) : TextBoxAutomationPeer(owner)
    {
        // why: without a help text of its own Avalonia gives the placeholder as one, which iOS says as the hint after the name
        protected override string? GetHelpTextCore()
        {
            var help = base.GetHelpTextCore();
            var repeats = help is not null && string.Equals(help, Owner.PlaceholderText, StringComparison.Ordinal)
                && GetName().Contains(help, StringComparison.OrdinalIgnoreCase);
            return repeats ? null : help;
        }
    }
}
