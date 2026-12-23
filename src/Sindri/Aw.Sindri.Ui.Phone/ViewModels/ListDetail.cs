using System.Collections.ObjectModel;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The list and the picked item of a tab. Wide, the list shows rows and only the picked item is drawn beside it. Narrow, every item is drawn.
/// Only one of <see cref="Stacked"/> and <see cref="Beside"/> holds items, so an item never has two boxes to type in.
/// </summary>
internal sealed class ListDetail : ObservableObject
{
    private readonly IReadOnlyList<IListed> _items;
    private readonly ObservableCollection<ListRow> _rows = [];
    private string? _id;
    private int _at;

    internal ListDetail(IReadOnlyList<IListed> items)
    {
        (_items, Stacked) = (items, items);
    }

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
            }
        }
    }

    public IReadOnlyList<ListRow> Rows => _rows;

    public IReadOnlyList<IListed> Stacked { get; private set => Set(ref field, value); }

    public IReadOnlyList<IListed> Beside { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether the picked item shows beside the list.</summary>
    public bool IsSplit { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the item that showed beside the list went away. Nothing takes its place until a tap.</summary>
    public bool IsGone { get; private set => Set(ref field, value); }

    /// <summary>Gets how many of the two columns the list's side takes.</summary>
    public int ListSpan => IsSplit ? 1 : 2;

    internal IListed? Picked => !IsGone && _at >= 0 && _at < _items.Count ? _items[_at] : null;

    internal void Pick(string id)
    {
        _id = id;
        Update();
    }

    /// <summary>Forgets the choice, so the first item is picked.</summary>
    internal void Forget() => (_id, _at) = (null, 0);

    /// <summary>
    /// Follows the items after they changed. The picked one stays picked. When it went while it showed beside the list, nothing is picked until a tap,
    /// so no other item's buttons slide under a finger. When it didn't show, its neighbour is picked.
    /// </summary>
    internal void Update()
    {
        var showed = IsWide && IsSplit && _id is not null;
        (IsGone, _at) = Follow(IndexOf(_id), _at, _items.Count, showed);
        var picked = Picked;
        _id = IsGone ? _id : picked?.Id;
        IsSplit = IsWide && _items.Count > 0;
        OnChanged(nameof(ListSpan));
        Stacked = IsWide ? [] : _items;
        Draw(IsSplit ? picked : null);
        List(IsSplit ? _items : [], picked);
    }

    // why: new rows are new buttons, and one replaced between a finger's press and its lift loses the tap
    private void List(IReadOnlyList<IListed> items, IListed? picked)
    {
        _rows.Follow([.. items.Select(i => new ListRow(i.Id, new PhoneCommand(() => Pick(i.Id))))], static r => r.Id);
        foreach (var (row, item) in _rows.Zip(items))
        {
            row.Show(item, ReferenceEquals(item, picked));
        }
    }

    // Where the picked item is now, or that it went while a person had it in front of them.
    private static (bool IsGone, int At) Follow(int found, int was, int count, bool showed) => found switch
    {
        >= 0 => (false, found),
        _ when showed && count > 0 => (true, was),
        _ => (false, Math.Clamp(was, 0, Math.Max(count - 1, 0))),
    };

    private void Draw(IListed? picked)
    {
        if (picked is null)
        {
            Beside = [];
        }
        else if (Beside is not [var shown] || !ReferenceEquals(shown, picked))
        {
            // why: the same item keeps its drawing, with the box's focus and cursor
            Beside = [picked];
        }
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
