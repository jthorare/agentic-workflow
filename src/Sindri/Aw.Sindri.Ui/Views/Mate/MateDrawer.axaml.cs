using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Mate;

namespace Aw.Sindri.Ui.Views.Mate;

/// <summary>The Centralized Mate's drawer (<see cref="MateDrawerViewModel"/>): the status card and the live terminal. A timer steps the terminal while the drawer is on screen.</summary>
internal sealed partial class MateDrawer : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private MateDrawerViewModel? _wired;

    public MateDrawer()
    {
        InitializeComponent();
        _tick.Tick += (_, _) => Vm?.Tick();
        DataContextChanged += OnDataContextChanged;
        AttachedToVisualTree += (_, _) => _tick.Start();
        DetachedFromVisualTree += (_, _) => _tick.Stop();
    }

    /// <summary>Puts keyboard focus in the terminal, so typing reaches the Mate.</summary>
    internal void FocusTerminal() => _ = MateTerminal.Focus();

    private MateDrawerViewModel? Vm => DataContext as MateDrawerViewModel;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        _wired?.DrawFrame = null;
        _wired = Vm;
        _wired?.DrawFrame = grid => MateTerminal.PaneDrawing.Draw(grid);
    }

    private void OnStart(object? sender, RoutedEventArgs e) => _ = Vm?.Start();

    private void OnClose(object? sender, RoutedEventArgs e) => Vm?.Close();
}
