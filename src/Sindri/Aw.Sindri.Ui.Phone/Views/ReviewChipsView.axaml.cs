using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: only the Reviews tab's XAML names it, which the analyzer cannot see
/// <summary>The coloured labels of a pull request or a check. Each says in words what its colour says.</summary>
internal sealed partial class ReviewChipsView : ItemsControl
#pragma warning restore MA0182
{
    public ReviewChipsView()
    {
        InitializeComponent();
    }

    protected override Type StyleKeyOverride => typeof(ItemsControl);
}
