using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <content>
/// Only the rows from the first one to a screen below what shows are built, and <see cref="ChatRows"/> measures those near the screen. The row at the top edge stays
/// there when rows change above it. While the screen is read aloud every row is built, because VoiceOver moves only to what is there.
/// </content>
internal sealed partial class PickList : ChatRows.IReader
{
    private const int First = 20;

    /// <summary>Defines <see cref="AllRows"/>.</summary>
    public static readonly StyledProperty<bool> AllRowsProperty = AvaloniaProperty.Register<PickList, bool>(nameof(AllRows));

    private readonly ObservableCollection<ListRow> _built = [];
    private IReadOnlyList<ListRow>? _rows;
    private ScrollViewer? _scroll;
    private (ListRow Row, double Share)? _place;
    private int _size = First;
    private bool _wanting;
    private bool _changed;

    /// <summary>Gets or sets a value indicating whether every row is built.</summary>
    public bool AllRows
    {
        get => GetValue(AllRowsProperty);
        set => SetValue(AllRowsProperty, value);
    }

    /// <inheritdoc />
    public Control? ReadingRow => RowList.GetRealizedContainers().FirstOrDefault(c => Y(c) + c.Bounds.Height > 0) ?? RowList.GetRealizedContainers().FirstOrDefault();

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AllRowsProperty)
        {
            Sync();
        }
        else if (change.Property == DataContextProperty)
        {
            Watch((DataContext as ListDetail)?.Rows);
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroll = this.FindAncestorOfType<ScrollViewer>();
        _scroll?.ScrollChanged += OnScroll;
        Watch((DataContext as ListDetail)?.Rows);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _scroll?.ScrollChanged -= OnScroll;
        (_scroll, _place) = (null, null);
        Watch(rows: null);
    }

    // Builds as far as the picked row, which may be further down than what a person has scrolled to.
    private void Sync()
    {
        var count = 0;
        var picked = -1;
        foreach (var row in _rows ?? [])
        {
            picked = row.IsOn ? count : picked;
            count++;
        }

        if (count == 0)
        {
            (_size, _place) = (First, null);   // why: what comes next is another list, as another column's cards
        }

        _size = Math.Max(_size, picked + 1);
        _built.Follow([.. (_rows ?? []).Take(AllRows ? count : _size)], static r => r.Id);
    }

    // why: the list's model outlives this view, so the view lets go of it when it leaves the screen
    private void Watch(IReadOnlyList<ListRow>? rows)
    {
        if (!ReferenceEquals(rows, _rows))
        {
            (_rows as INotifyCollectionChanged)?.CollectionChanged -= OnRows;
            _rows = rows;
            (_rows as INotifyCollectionChanged)?.CollectionChanged += OnRows;
            _size = First;
        }

        Sync();
    }

    // why: rows of one height that come or go above change nothing about the list's height, so no scroll is raised that would keep the place
    private void OnRows(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_changed)
        {
            // why: taken before the first of a read's changes, while the rows are still laid out as the person sees them
            (_changed, _place) = (true, Top());
            Dispatcher.UIThread.Post(Changed);
        }

        Sync();
    }

    private void Changed()
    {
        _changed = false;
        UpdateLayout();
        // why: a change of the list's height raised a scroll in that pass, which moved the list; a second Stay before the rows are
        // arranged again would move it once more, by one row
        UpdateLayout();
        Stay();
        Want();
    }

    private double Y(Control row) => _scroll is null ? 0 : row.TranslatePoint(default, _scroll)?.Y ?? 0;

    private void OnScroll(object? sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentDelta != default || e.ViewportDelta != default)
        {
            Stay();
        }
        else
        {
            _place = Top();
        }

        CatchUp();
        Want();
    }

    // The row at the top edge and how much of it is above the edge; null while what stands over the list still shows.
    private (ListRow Row, double Share)? Top()
    {
        if (Y(RowList) >= 0 || ReadingRow is not { Bounds.Height: > 0, DataContext: ListRow row } top)
        {
            return null;
        }

        return (row, -Y(top) / top.Bounds.Height);
    }

    private void Stay()
    {
        if (_scroll is null || _place is not { } place)
        {
            return;
        }

        if (RowList.ContainerFromItem(place.Row) is not { } built)
        {
            _place = Top();   // why: the row being read is gone, so the one that is there now stays
            return;
        }

        var by = Y(built) + (place.Share * built.Bounds.Height);
        if (Math.Abs(by) > 0.5)
        {
            _scroll.Offset = new Vector(_scroll.Offset.X, _scroll.Offset.Y + by);
        }
    }

    // why: rows that a fold or a text size change left in their old layout get the new one before they are seen
    private void CatchUp()
    {
        if (RowList.ItemsPanelRoot is ChatRows { HasLate: true } panel)
        {
            var place = _place ?? Top();
            panel.InvalidateMeasure();
            UpdateLayout();
            _place = place;
            Stay();
        }
    }

    // why: asked from a scroll that a layout raised, where rows must not be added
    private void Want()
    {
        if (!_wanting)
        {
            _wanting = true;
            Dispatcher.UIThread.Post(Grow);
        }
    }

    private void Grow()
    {
        _wanting = false;
        if (_scroll is { Viewport.Height: > 0 } scroll && IsEffectivelyVisible && _built.Count < (_rows?.Count ?? 0)
            && Y(RowList) + RowList.Bounds.Height < 2 * scroll.Viewport.Height)
        {
            _size = _built.Count + First;
            Sync();
            UpdateLayout();
            Want();
        }
    }
}
