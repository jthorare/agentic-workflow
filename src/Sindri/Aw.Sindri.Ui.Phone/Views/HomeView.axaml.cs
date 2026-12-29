using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The tabs of a connected computer. It binds; its one act of its own is to put the keyboard away.</summary>
internal sealed partial class HomeView : UserControl
#pragma warning restore MA0182
{
    /// <summary>Gets what turns an icon's path data into the drawing. The view models hold text, so they need no renderer.</summary>
    public static FuncValueConverter<string?, Geometry?> Drawing { get; } = new(static data => data is null ? null : StreamGeometry.Parse(data));

    /// <summary>How long the page takes no touch once the link is back. A guess, to tune on the Duo.</summary>
    internal static readonly TimeSpan TouchHold = TimeSpan.FromMilliseconds(400);

    public HomeView()
    {
        InitializeComponent();
    }

    private void OnHideKeyboard(object? sender, RoutedEventArgs e) => _ = TopLevel.GetTopLevel(this)?.FocusManager?.Focus(element: null);
}
