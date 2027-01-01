using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: only the Projects tab's XAML names it, which the analyzer cannot see
/// <summary>The coloured labels of a project or an issue. Each says in words what its colour says.</summary>
internal sealed partial class ProjectChipsView : ItemsControl
#pragma warning restore MA0182
{
    public ProjectChipsView()
    {
        InitializeComponent();
    }

    protected override Type StyleKeyOverride => typeof(ItemsControl);
}
