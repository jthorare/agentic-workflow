using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: only the diff's XAML names it, which the analyzer cannot see
/// <summary>A line of code that VoiceOver reads with its number and what happened to it. A plain text block says its text only.</summary>
internal sealed class DiffLineText : TextBlock
#pragma warning restore MA0182
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(DiffLineText owner) : TextBlockAutomationPeer(owner)
    {
        protected override string? GetNameCore() => AutomationProperties.GetName(Owner) ?? base.GetNameCore();
    }
}
