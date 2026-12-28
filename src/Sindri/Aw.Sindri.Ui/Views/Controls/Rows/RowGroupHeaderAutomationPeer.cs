using Avalonia.Automation;
using Avalonia.Automation.Peers;

namespace Aw.Sindri.Ui.Views.Controls.Rows;

/// <summary>
/// The screen-reader face of a <see cref="RowGroupHeader"/>. A border's own peer is no element at all. The fold is a word of the name, and the only place it is said.
/// </summary>
/// <param name="owner">The header.</param>
internal sealed class RowGroupHeaderAutomationPeer(RowGroupHeader owner) : ControlAutomationPeer(owner)
{
    /// <summary>Tells the screen reader the name changed because the group folded or unfolded.</summary>
    /// <param name="before">The name before.</param>
    /// <param name="after">The name now.</param>
    internal void Folded(string? before, string? after) => RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, after);
}
