using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The card's drawer (continued): where Details stand when they are shown.</summary>
internal sealed partial class BoardCardDetailPanel
{
    // why: one scroll viewer serves every card, so it would keep the last one's place
    private void OpenDetailsAtTheirTop()
    {
        if (DetailPropertiesSection.Content is Control details)
        {
            details.DataContextChanged += (_, _) => DetailPropertiesSection.Offset = default;
        }

        DetailPropertiesSection.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                DetailPropertiesSection.Offset = default;
            }
        };
    }
}
