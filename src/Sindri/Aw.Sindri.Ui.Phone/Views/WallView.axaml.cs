using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Layout;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Live Wall: the pane is drawn at the computer's own width and panned, never refitted.</summary>
internal sealed partial class WallView : UserControl
{
    private readonly TerminalPaneControl _pane = new() { Width = 1, Height = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, TerminalFontSize = 11 };
    private WallViewModel? _shown;

    public WallView()
    {
        InitializeComponent();
        Scroller.Content = _pane;
        _pane.SizeChanged += (_, _) => Draw();   // the first layout measures a cell, which sizes the pane
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _shown?.PropertyChanged -= Follow;
        _shown = DataContext as WallViewModel;
        _shown?.PropertyChanged += Follow;

        Draw();
    }

    private void Follow(object? sender, PropertyChangedEventArgs e) => Draw();

    private void Draw()
    {
        var grid = _shown?.Grid;
        _pane.Dimmed = _shown is { IsLive: false };
        _pane.Draw(grid);
        if (grid is not null && _pane.CellSize.Width > 0)
        {
            (_pane.Width, _pane.Height) = (grid.Width * _pane.CellSize.Width, grid.Rows * _pane.CellSize.Height);
        }
    }
}
