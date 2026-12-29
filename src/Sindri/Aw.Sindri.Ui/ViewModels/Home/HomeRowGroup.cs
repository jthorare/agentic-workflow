using System.Collections;
using System.Collections.ObjectModel;
using Aw.Sindri.Ui.ViewModels.Rows;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>One group of the Home list: its heading, its row count and its rows in ranked order (home spec §7.1). Home keeps one object per heading and changes its rows in place, so its head and its fold stay through a read.</summary>
/// <param name="heading">The heading, in sentence case.</param>
internal sealed class HomeRowGroup(string heading) : ObservableObject, IRowGroupHeading
{
    private string? _folded;

    /// <inheritdoc />
    public string Heading => IsCollapsed && _folded is { } said ? said : heading;

    /// <inheritdoc />
    public int? Total { get; private set; }

    /// <inheritdoc />
    public bool NamesItsRows => IsCollapsed && _folded is not null;

    /// <inheritdoc />
    public string? Summary => null;

    /// <inheritdoc />
    public bool IsCollapsed
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(Heading));
        }
    }

    /// <inheritdoc />
    public IEnumerable Items => Rows;

    /// <summary>The rows the group shows.</summary>
    public ObservableCollection<HomeRowItem> Rows { get; } = [];

    /// <summary>Takes what the head says when the group shows fewer rows than it has, or names them while folded.</summary>
    /// <param name="folded">The folded head's words, or null for the heading alone.</param>
    /// <param name="total">How many rows the group has.</param>
    internal void Say(string? folded, int total)
    {
        if (!string.Equals(folded, _folded, StringComparison.Ordinal) || total != Total)
        {
            (_folded, Total) = (folded, total);
            OnChanged(nameof(Heading));
        }
    }
}
