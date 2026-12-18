using Aw.Sindri.Ui.Services;

namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>Pane sizing and column density controls (<see cref="LiveWallViewModel"/>, continued).</summary>
internal sealed partial class LiveWallViewModel
{
    private int? _gridColumnsOverride;

    /// <summary>Height preset for Grid panes (240 Compact, 360 Medium, 520 Tall).</summary>
    public double PaneHeight { get; private set => Set(ref field, value); } = 360;

    /// <summary>True when Compact (240 px) pane height is selected.</summary>
    public bool IsCompactHeight => PaneHeight <= 260;

    /// <summary>True when Medium (360 px) pane height is selected.</summary>
    public bool IsMediumHeight => PaneHeight is > 260 and < 460;

    /// <summary>True when Tall (520 px) pane height is selected.</summary>
    public bool IsTallHeight => PaneHeight >= 460;

    /// <summary>Column width in Columns layout mode (resizable with - / + buttons).</summary>
    public double ColumnPaneWidth { get; private set => Set(ref field, value); } = 460;

    /// <summary>Raised when a pane is zoomed so the view moves focus into the zoomed card and replays its cached frame.</summary>
    internal event EventHandler<WallPaneEventArgs>? ZoomedFocusRequested;

    /// <summary>Sets the Grid pane height preset.</summary>
    internal void SetPaneHeight(double height)
    {
        PaneHeight = Math.Clamp(height, 200, 720);
        Changed(nameof(IsCompactHeight), nameof(IsMediumHeight), nameof(IsTallHeight));
    }

    /// <summary>Steps column count (Grid mode) or pane width (Columns mode) wider or narrower.</summary>
    internal void AdjustPaneSize(bool larger)
    {
        if (IsGridMode)
        {
            var current = _gridColumnsOverride ?? GridColumns;
            var next = Math.Clamp(larger ? current - 1 : current + 1, 1, 4);
            _gridColumnsOverride = next;
            GridColumns = next;
            SetPaneHeight(larger ? PaneHeight + 80 : PaneHeight - 80);
            return;
        }

        ColumnPaneWidth = Math.Clamp(ColumnPaneWidth + (larger ? 100 : -100), 320, 1200);
    }

    private void ApplyViewportWidth(double width)
    {
        if (_gridColumnsOverride.HasValue)
        {
            return;
        }

        var cols = WallLayoutStore.GridColumnsForWidth(width);
        if (cols != GridColumns)
        {
            GridColumns = cols;
        }
    }
}
