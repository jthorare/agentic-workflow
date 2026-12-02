using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Context.FileMap;

/// <summary>A grid whose column widths come from a layout string ("2*,3*,0,2*"), so the Files view's header and its rows hide the same columns (#3675).</summary>
internal sealed class FileColumnsGrid : Grid
{
    /// <summary>The widths, as a Grid's ColumnDefinitions text.</summary>
    internal static readonly StyledProperty<string> LayoutProperty = AvaloniaProperty.Register<FileColumnsGrid, string>(nameof(Layout), defaultValue: AllColumns);

    private const string AllColumns = "2*,3*,2*,2*";

    public FileColumnsGrid()
    {
        ColumnDefinitions = ColumnDefinitions.Parse(AllColumns);
    }

    static FileColumnsGrid()
    {
        LayoutProperty.Changed.AddClassHandler<FileColumnsGrid>(static (grid, e) => grid.ColumnDefinitions = ColumnDefinitions.Parse((string?)e.NewValue ?? AllColumns));
    }

    /// <summary>The widths.</summary>
    public string Layout
    {
        get => GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }
}
