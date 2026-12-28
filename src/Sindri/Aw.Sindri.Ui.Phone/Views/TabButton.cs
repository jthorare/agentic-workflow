using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: HomeView.axaml places it, which the analyzer cannot see
/// <summary>A tab's button.</summary>
internal sealed class TabButton : Button
#pragma warning restore MA0182
{
    protected override Type StyleKeyOverride => typeof(Button);
}
