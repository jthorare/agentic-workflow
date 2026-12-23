using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The list and the picked item of a tab. Wide, the list shows rows and only the picked item is drawn beside it. Narrow, every item is drawn.
/// Only one of <see cref="Stacked"/> and <see cref="Beside"/> holds items, so an item never has two boxes to type in.
/// </summary>
internal sealed class ListDetail : ObservableObject
{
    private readonly IReadOnlyList<IListed> _items;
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

    public IReadOnlyList<ListRow> Rows { get; private set => Set(ref field, value); } = [];

    public IReadOnlyList<IListed> Stacked { get; private set => Set(ref field, value); }

    public IReadOnlyList<IListed> Beside { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets a value indicating whether the picked item shows beside the list.</summary>
    public bool IsSplit { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the item that showed beside the list went away. Nothing takes its place until a tap.</summary>
    public bool IsGone { get; private set => Set(ref field, value); }

    /// <summary>Gets how many of the two columns the list's side takes.</summary>
    public int ListSpan => IsSplit ? 1 : 2;

    internal IListed? Picked => !IsGone && _at >= 0 && _at < _items.Count ? _items[_at] : null;

    internal void Pick(IListed item)
    {
        _id = item.Id;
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
        var found = IndexOf(_id);
        IsGone = found < 0 && _id is not null && IsWide && IsSplit && _items.Count > 0;
        if (!IsGone)
        {
            _at = found >= 0 ? found : Math.Clamp(_at, 0, Math.Max(_items.Count - 1, 0));
            _id = Picked?.Id;
        }

        var picked = Picked;
        IsSplit = IsWide && _items.Count > 0;
        OnChanged(nameof(ListSpan));
        Stacked = IsWide ? [] : _items;
        Draw(IsSplit ? picked : null);
        Rows = IsSplit ? [.. _items.Select(item => new ListRow(item.Title, item.Summary, ReferenceEquals(item, picked), new PhoneCommand(() => Pick(item))))] : [];
    }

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
