using Aw.Sindri.Ui.Services;

namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>Pane sizing and column density controls (<see cref="LiveWallViewModel"/>, continued).</summary>
internal sealed partial class LiveWallViewModel
{
    private int? _gridColumnsOverride;

    /// <summary>Shortest a Grid pane gets: the pane card's own 240 px floor plus its 4 px margin on both sides. A taller window stretches the rows; a shorter one scrolls.</summary>
    internal const double MinPaneHeight = 248;

    private double _viewportHeight;

    /// <summary>Height of each Grid row: the viewport height split across the rows, never under <see cref="MinPaneHeight"/> (the Grid scrolls only then). 360 until the view reports a height.</summary>
    public double PaneHeight
    {
        get
        {
            if (_viewportHeight <= 0)
            {
                return 360;
            }

            return Math.Max(MinPaneHeight, Math.Floor(_viewportHeight / GridRows));
        }
    }

    /// <summary>Rows the Grid lays the visible panes in (at least 1).</summary>
    public int GridRows => Math.Max(1, (int)Math.Ceiling(VisiblePanes.Count / (double)Math.Max(1, GridColumns)));

    /// <summary>The Grid button's text: the real columns x rows, for example <c lang="text">Grid (4x2)</c>.</summary>
    public string GridLabel => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Grid ({GridColumns}x{GridRows})");

    /// <summary>The Grid button's accessible name.</summary>
    public string GridLayoutName => GridLabel + " layout";

    /// <summary>Column width in Columns layout mode (resizable with - / + buttons).</summary>
    public double ColumnPaneWidth { get; private set => Set(ref field, value); } = 460;

    /// <summary>Raised when a pane is zoomed so the view moves focus into the zoomed card and replays its cached frame.</summary>
    internal event EventHandler<WallPaneEventArgs>? ZoomedFocusRequested;

    /// <summary>Updates the Grid row height from the Grid viewport's height.</summary>
    internal void UpdateViewportHeight(double height)
    {
        if (height <= 0 || Math.Abs(height - _viewportHeight) < 0.5)   // a hidden grid reports 0: keep the last real height
        {
            return;
        }

        _viewportHeight = height;
        Changed(nameof(PaneHeight));
    }

    /// <summary>Raises <see cref="PaneHeight"/> and the Grid label again after the row count (pane count or column count) changed.</summary>
    private void RefillRows() => Changed(nameof(PaneHeight), nameof(GridRows), nameof(GridLabel), nameof(GridLayoutName));

    /// <summary>Steps column count (Grid mode) or pane width (Columns mode) wider or narrower.</summary>
    internal void AdjustPaneSize(bool larger)
    {
        if (IsGridMode)
        {
            var current = _gridColumnsOverride ?? GridColumns;
            var next = Math.Clamp(larger ? current - 1 : current + 1, 1, 4);
            _gridColumnsOverride = next;
            GridColumns = next;
            RefillRows();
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
            RefillRows();
        }
    }
}
