using System.Collections;
using System.Collections.ObjectModel;
using Aw.Sindri.Ui.ViewModels.Rows;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>One group of the Home list: its heading, its row count and its rows in ranked order (home spec §7.1). Home keeps one object per heading and changes its rows in place, so its head and its fold stay through a read.</summary>
/// <param name="heading">The heading, in sentence case.</param>
internal sealed class HomeRowGroup(string heading) : ObservableObject, IRowGroupHeading
{
    /// <inheritdoc />
    public string Heading { get; } = heading;

    /// <inheritdoc />
    public string? Summary => null;

    /// <inheritdoc />
    public bool IsCollapsed
    {
        get;
        set => Set(ref field, value);
    }

    /// <inheritdoc />
    public IEnumerable Items => Rows;

    /// <summary>The rows the group shows.</summary>
    public ObservableCollection<HomeRowItem> Rows { get; } = [];
}
