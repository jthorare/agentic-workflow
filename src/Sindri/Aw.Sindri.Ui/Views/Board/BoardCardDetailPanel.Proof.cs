using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The open card's proof in the panel (continued): an outcome on the board opens the card there.</summary>
internal sealed partial class BoardCardDetailPanel
{
    /// <summary>Gives the focus to the proof, or to the close button when the card has none.</summary>
    internal void FocusProof()
    {
        if (!DetailProof.FocusProof())
        {
            _ = this.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(static b => string.Equals(b.Name, "DetailCloseButton", StringComparison.Ordinal))?.Focus(NavigationMethod.Tab);
        }
    }
}
