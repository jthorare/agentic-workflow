using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A list that builds only from its first item to a screen below what shows, and <see cref="ChatRows"/> measures those near the screen. The item at the top
/// edge stays there when items change above it. While the screen is read aloud every item is built, because VoiceOver moves only to what is there.
/// </summary>
internal sealed class NearItems : ItemsControl, ChatRows.IReader
#pragma warning restore MA0182
{
    /// <summary>Defines <see cref="Source"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<object>?> SourceProperty = AvaloniaProperty.Register<NearItems, IReadOnlyList<object>?>(nameof(Source));

    /// <summary>Defines <see cref="AllRows"/>.</summary>
    public static readonly StyledProperty<bool> AllRowsProperty = AvaloniaProperty.Register<NearItems, bool>(nameof(AllRows));

    private readonly ObservableCollection<object> _built = [];
    private IReadOnlyList<object>? _items;
    private ScrollViewer? _scroll;
    private (string Key, double Share)? _place;
    private int _size;
    private bool _wanting;
    private bool _changed;
    private bool _stale;

    public NearItems()
    {
        ItemsSource = _built;
    }

    /// <summary>Gets or sets every item of the list.</summary>
    public IReadOnlyList<object>? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether every item is built.</summary>
    public bool AllRows
    {
        get => GetValue(AllRowsProperty);
        set => SetValue(AllRowsProperty, value);
    }

    /// <summary>Gets or sets how many items are built at a time; the taller they are, the fewer.</summary>
    public int Step { get; set; } = 20;

    /// <summary>Gets how many times the whole list was gone through.</summary>
    internal int Passes { get; private set; }

    /// <summary>Gets or sets what makes two items the same one.</summary>
    internal Func<object, string> KeyOf { get; set; } = static _ => string.Empty;

    /// <summary>Gets or sets which item a person works in; the list is built as far as that one.</summary>
    internal Func<object, bool> IsPicked { get; set; } = static _ => false;

    /// <inheritdoc />
    public Control? ReadingRow => GetRealizedContainers().FirstOrDefault(c => Y(c) + c.Bounds.Height > 0) ?? GetRealizedContainers().FirstOrDefault();

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ItemsControl);

    // Builds as far as the picked item and the one being read, which may be further down than what was built.
    internal void Sync()
    {
        Passes++;
        DropGone();
        var count = 0;
        var needed = 0;
        foreach (var item in _items ?? [])
        {
            count++;
            if (IsPicked(item) || (_place is { } place && string.Equals(KeyOf(item), place.Key, StringComparison.Ordinal)))
            {
                needed = count;
            }
        }

        if (count == 0)
        {
            (_size, _place) = (Step, null);   // why: what comes next is another list, as another column's cards
        }

        _size = Math.Max(Math.Max(_size, Step), needed);
        _built.Follow([.. (_items ?? []).Take(AllRows ? count : _size)], KeyOf);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AllRowsProperty)
        {
            Sync();
        }
        else if (change.Property == SourceProperty)
        {
            Watch(Source);
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroll = this.FindAncestorOfType<ScrollViewer>();
        _scroll?.ScrollChanged += OnScroll;
        Watch(Source);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _scroll?.ScrollChanged -= OnScroll;
        (_scroll, _place) = (null, null);
        Watch(items: null);
    }

    // why: the list's model outlives this view, so the view lets go of it when it leaves the screen
    private void Watch(IReadOnlyList<object>? items)
    {
        if (!ReferenceEquals(items, _items))
        {
            if (_stale)
            {
                Sync();   // why: what left the old list goes before the new one is compared with what is built
            }

            (_items as INotifyCollectionChanged)?.CollectionChanged -= OnItems;
            _items = items;
            (_items as INotifyCollectionChanged)?.CollectionChanged += OnItems;
            (_size, _place) = (Step, null);
        }

        Sync();
    }

    // why: items of one height that come or go above change nothing about the list's height, so no scroll is raised that would keep the place
    private void OnItems(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_changed)
        {
            // why: taken before the first of a read's changes, while the items are still laid out as the person sees them
            (_changed, _place) = (true, Top());
            Dispatcher.UIThread.Post(Changed, DispatcherPriority.BeforeRender);   // why: ahead of the layout, so no frame is drawn with the old items
        }

        // why: a read changes the list one item at a time, and going through it after each one costs the square of its length
        _stale = true;
        if (_items is { Count: 0 })
        {
            (_size, _place) = (Step, null);   // why: all items left, so what comes next is another list, also within one read
        }
    }

    // why: an item that left and has a new one of the same key must not stand in for it
    private void DropGone()
    {
        if (!_stale)
        {
            return;
        }

        _stale = false;
        var there = new HashSet<object>(_items ?? [], ReferenceEqualityComparer.Instance);
        for (var i = _built.Count - 1; i >= 0; i--)
        {
            if (!there.Contains(_built[i]))
            {
                _built.RemoveAt(i);
            }
        }
    }

    private void Changed()
    {
        _changed = false;
        if (_stale)
        {
            Sync();
        }

        // why: the first layout of new items raises a scroll that moves to the place; only the second arranges that move, else Stay moves as far again
        UpdateLayout();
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

    // The item at the top edge and how much of it is above the edge; null while what stands over the list still shows.
    private (string Key, double Share)? Top()
    {
        if (Y(this) >= 0 || ReadingRow is not { Bounds.Height: > 0, DataContext: { } item } top)
        {
            return null;
        }

        return (KeyOf(item), -Y(top) / top.Bounds.Height);
    }

    private void Stay()
    {
        if (_scroll is null || _place is not var (key, share))
        {
            return;
        }

        if (_built.FirstOrDefault(i => string.Equals(KeyOf(i), key, StringComparison.Ordinal)) is not { } item || ContainerFromItem(item) is not { } built)
        {
            _place = Top();   // why: the item being read is gone, so the one that is there now stays
            return;
        }

        var by = Y(built) + (share * built.Bounds.Height);
        if (Math.Abs(by) > 0.5)
        {
            _scroll.Offset = new Vector(_scroll.Offset.X, _scroll.Offset.Y + by);
        }
    }

    // why: rows that a fold or a text size change left in their old layout get the new one before they are seen
    private void CatchUp()
    {
        if (ItemsPanelRoot is ChatRows { HasLate: true } panel)
        {
            var place = _place ?? Top();
            panel.InvalidateMeasure();
            UpdateLayout();
            _place = place;
            Stay();
        }
    }

    // why: asked from a scroll that a layout raised, where items must not be added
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
        if (_scroll is { Viewport.Height: > 0 } scroll && IsEffectivelyVisible && _built.Count < (_items?.Count ?? 0)
            && Y(this) + Bounds.Height < 2 * scroll.Viewport.Height)
        {
            _size = _built.Count + Step;
            Sync();
            UpdateLayout();
            Want();
        }
    }
}
