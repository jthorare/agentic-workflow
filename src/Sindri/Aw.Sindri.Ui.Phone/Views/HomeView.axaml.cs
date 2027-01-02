using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The tabs of a connected computer. It binds; of its own it only puts the keyboard away.</summary>
internal sealed partial class HomeView : UserControl
#pragma warning restore MA0182
{
    /// <summary>Gets what turns an icon's path data into the drawing. The view models hold text, so they need no renderer.</summary>
    public static FuncValueConverter<string?, Geometry?> Drawing { get; } = new(static data => data is null ? null : StreamGeometry.Parse(data));

    private HomeViewModel? _home;

    public HomeView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => ResizeTabs();
        AttachedToVisualTree += (_, _) => Watch(DataContext as HomeViewModel);
        DetachedFromVisualTree += (_, _) => Watch(home: null);
        DataContextChanged += (_, _) => Watch(TopLevel.GetTopLevel(this) is null ? null : DataContext as HomeViewModel);
        DataContextChanged += (_, _) => (DataContext as HomeViewModel)?.LayOut = UpdateLayout;
    }

    /// <summary>Gets what lies a sheet over the whole page, the tab bar too.</summary>
    internal ModalSheetHost Sheets => Overflow;

    private void ResizeTabs() => _home?.IsWide = Bounds.Width >= 700;

    private void OpenMore(object? sender, RoutedEventArgs e)
    {
        if (_home is not { } home)
        {
            return;
        }

        var list = new StackPanel();
        foreach (var page in home.Secondary)
        {
            var button = new Button { Content = page.IsShown ? $"{page.Label} (selected)" : page.Label };
            button.Classes.Add("phone");
            button.Classes.Add("row");
            button.Click += (_, _) =>
            {
                home.Tab = page.Label;
                Overflow.Dismiss();
            };
            list.Children.Add(button);
        }

        Overflow.Present(More, "More", list, fallback: () => this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(static b => b.IsEffectivelyVisible && b.Classes.Contains("tab") && b.Classes.Contains("on")));
    }

    private void Watch(HomeViewModel? home)
    {
        _home = home;
        ResizeTabs();
    }

    private void OnHideKeyboard(object? sender, RoutedEventArgs e) => _ = TopLevel.GetTopLevel(this)?.FocusManager?.Focus(element: null);
}
