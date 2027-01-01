using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: PhoneView.axaml places it in a data template, which the analyzer cannot see
/// <summary>The tabs of a connected computer. It binds; of its own it puts the keyboard away, and holds touches off for a moment when the link returns.</summary>
internal sealed partial class HomeView : UserControl
#pragma warning restore MA0182
{
    /// <summary>Gets what turns an icon's path data into the drawing. The view models hold text, so they need no renderer.</summary>
    public static FuncValueConverter<string?, Geometry?> Drawing { get; } = new(static data => data is null ? null : StreamGeometry.Parse(data));

    /// <summary>How long the page takes no touch once the link is back. A guess, to tune on the Duo.</summary>
    internal static readonly TimeSpan TouchHold = TimeSpan.FromMilliseconds(400);

    private HomeViewModel? _home;
    private bool _live;
    private ITimer? _hold;
    private int _holds;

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
        _home?.PropertyChanged -= OnHomeChanged;
        Release();
        _home = home;
        ResizeTabs();
        _live = home is { IsLive: true };
        home?.PropertyChanged += OnHomeChanged;
    }

    private void OnHomeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_home is not { } home || home.IsLive == _live)
        {
            return;
        }

        _live = home.IsLive;
        if (_live && !home.IsComingUp)
        {
            Hold(home.Clock);
        }
    }

    // why: the banner leaves and the page moves up under a finger just as its rows can be tapped again. A screen reader presses without touching the
    // glass, so it is not held.
    private void Hold(TimeProvider clock)
    {
        Release();
        ScreenArea.IsHitTestVisible = false;
        var mine = _holds;
        _hold = clock.CreateTimer(
            _ => Dispatcher.UIThread.Post(() =>
            {
                // why: an earlier hold's end may still be on its way when a new one runs
                if (mine == _holds)
                {
                    Release();
                }
            }),
            state: null,
            TouchHold,
            Timeout.InfiniteTimeSpan);
    }

    private void Release()
    {
        _holds++;
        _hold?.Dispose();
        _hold = null;
        ScreenArea.IsHitTestVisible = true;
    }

    private void OnHideKeyboard(object? sender, RoutedEventArgs e) => _ = TopLevel.GetTopLevel(this)?.FocusManager?.Focus(element: null);
}
