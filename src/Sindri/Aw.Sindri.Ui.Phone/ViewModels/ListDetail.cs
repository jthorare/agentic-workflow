using System.Collections.ObjectModel;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The list and the picked item of a tab. Wide, the list shows rows and only the picked item is drawn beside it. Narrow, every item is drawn,
/// or, for a tab whose items open as pages, the rows show and a tap opens the item over them.
/// Only one of <see cref="Stacked"/> and <see cref="Beside"/> holds items, so an item never has two boxes to type in.
/// </summary>
internal sealed class ListDetail : ObservableObject
{
    private readonly IReadOnlyList<IListed> _items;
    private readonly ObservableCollection<ListRow> _rows = [];
    private readonly bool _pages;
    private string? _id;
    private int _at;
    private bool _opened;

    /// <summary>A tab's list.</summary>
    /// <param name="items">Its items, in order.</param>
    /// <param name="pages">Whether a narrow phone shows rows that open an item as its own page, not every item.</param>
    internal ListDetail(IReadOnlyList<IListed> items, bool pages = false)
    {
        (_items, _pages, Stacked) = (items, pages, pages ? [] : items);
        Back = new PhoneCommand(Close);
    }

    /// <summary>Gets or sets what is told that another item is drawn, or none.</summary>
    internal Action? Drawn { get; set; }

    /// <summary>Gets or sets what brings the picked item into view; the view sets it.</summary>
    internal Action? BringUp { get; set; }

    /// <summary>Gets what closes the page and shows the rows again.</summary>
    public PhoneCommand Back { get; }

    /// <summary>Gets or sets a value indicating whether the list and the picked item have room side by side.</summary>
    internal bool IsWide
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Update();
                OnChanged(nameof(IsWide));
            }
        }
    }

    public IReadOnlyList<ListRow> Rows => _rows;

    public IReadOnlyList<IListed> Stacked { get; private set => Set(ref field, value); }

    public IReadOnlyList<IListed> Beside { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether the picked item shows beside the list.</summary>
    public bool IsSplit { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the picked item has the narrow phone to itself.</summary>
    public bool IsPage { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the rows show.</summary>
    public bool ShowsRows => IsSplit || (_pages && !IsPage);

    /// <summary>Gets a value indicating whether the picked item's side shows: beside the list, or instead of it.</summary>
    public bool ShowsItem => IsSplit || IsPage;

    /// <summary>Gets the column the picked item's side starts in.</summary>
    public int ItemColumn => IsSplit ? 1 : 0;

    /// <summary>Gets a value indicating whether the item that showed beside the list went away. Nothing takes its place until a tap.</summary>
    public bool IsGone { get; private set => Set(ref field, value); }

    /// <summary>Gets how many of the two columns the list's side takes.</summary>
    public int ListSpan => IsSplit ? 1 : 2;

    internal IListed? Picked => !IsGone && _at >= 0 && _at < _items.Count ? _items[_at] : null;

    /// <summary>Whether an item is in this list now.</summary>
    /// <param name="id">The item.</param>
    /// <returns>True when it is.</returns>
    internal bool Holds(string id) => IndexOf(id) >= 0;

    /// <summary>A person chose an item. On a narrow phone it opens as a page, when this tab has pages.</summary>
    /// <param name="id">The item.</param>
    internal void Pick(string id)
    {
        _opened = _pages;
        Lead(id);
    }

    /// <summary>Picks an item without opening it as a page: the one a person had in front of them.</summary>
    /// <param name="id">The item.</param>
    internal void Lead(string id)
    {
        _id = id;
        Update();
    }

    /// <summary>Picks an item and scrolls to it, for a tap somewhere else that leads here.</summary>
    /// <param name="id">The item.</param>
    internal void Seek(string id)
    {
        Pick(id);
        BringUp?.Invoke();
    }

    /// <summary>Forgets the choice, so the first item is picked.</summary>
    internal void Forget() => (_id, _at, _opened) = (null, 0, false);

    // why: the card stays picked, so opening the phone shows it again; one that is gone has nothing to come back to
    private void Close()
    {
        _opened = false;
        if (IsGone)
        {
            Forget();
        }

        Update();
    }

    /// <summary>
    /// Follows the items after they changed. The picked one stays picked. When it went while it showed beside the list, nothing is picked until a tap,
    /// so no other item's buttons slide under a finger. When it didn't show, its neighbour is picked.
    /// </summary>
    internal void Update()
    {
        var page = _opened && !IsWide;
        Place(page);
        Side(IsWide && _items.Count > 0, page);
        Stacked = IsWide || _pages ? [] : _items;
        Draw(ShowsItem ? Picked : null);
        List(IsSplit || _pages ? _items : [], IsSplit ? Picked : null);
    }

    private void Side(bool split, bool page)
    {
        if ((split, page) == (IsSplit, IsPage))
        {
            return;
        }

        (IsSplit, IsPage) = (split, page);
        foreach (var name in (string[])[nameof(ListSpan), nameof(ShowsRows), nameof(ShowsItem), nameof(ItemColumn)])
        {
            OnChanged(name);
        }
    }

    // Finds the picked item again. What showed until now decides whether a person had it in front of them.
    private void Place(bool page)
    {
        var showed = ((IsWide && IsSplit) || IsPage) && _id is not null;
        (IsGone, _at) = Follow(IndexOf(_id), _at, _items.Count, showed && (_items.Count > 0 || page));
        _id = IsGone ? _id : Picked?.Id;
    }

    // why: new rows are new buttons, and one replaced between a finger's press and its lift loses the tap
    private void List(IReadOnlyList<IListed> items, IListed? picked)
    {
        _rows.Follow(items, static r => r.Id, static i => i.Id, i =>
        {
            var id = i.Id;   // why: the row outlives this read's item, and must not keep it
            return new ListRow(id, new PhoneCommand(() => Pick(id)));
        });
        foreach (var (row, item) in _rows.Zip(items))
        {
            row.Show(item, ReferenceEquals(item, picked));
        }
    }

    // Where the picked item is now, or that it went while a person had it in front of them.
    private static (bool IsGone, int At) Follow(int found, int was, int count, bool showed) => found switch
    {
        >= 0 => (false, found),
        _ when showed => (true, was),
        _ => (false, Math.Clamp(was, 0, Math.Max(count - 1, 0))),
    };

    private void Draw(IListed? picked)
    {
        if (picked is null)
        {
            if (Beside.Count == 0)
            {
                return;
            }

            Beside = [];
        }
        else if (Beside is not [var shown] || !ReferenceEquals(shown, picked))
        {
            Beside = [picked];
        }
        else
        {
            // why: the same item keeps its drawing, with the box's focus and cursor
            return;
        }

        Drawn?.Invoke();
    }

    private int IndexOf(string? id)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
