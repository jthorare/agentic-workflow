using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>A group of sessions on the Agents page ("Needs you", "Started by Sindri", "Working", "Idle", "Other"): its rows, in order, expanded unless folded.</summary>
/// <param name="name">The group's name.</param>
/// <param name="expanded">True to start expanded; false to start folded (for example Other).</param>
internal sealed class SessionGroupViewModel(string name, bool expanded = true) : ObservableObject
{
    /// <summary>The group's name.</summary>
    public string Name { get; } = name;

    /// <summary>The group's rows.</summary>
    public ObservableCollection<SessionRowViewModel> Rows { get; } = [];

    private bool _unfolded = expanded;
    private bool _revealed;

    /// <summary>True while the rows show.</summary>
    public bool IsExpanded => _unfolded || _revealed;

    /// <summary>The header: the name and the row count.</summary>
    public string Header => Labels.GroupHeader(Name, Rows.Count);

    /// <summary>One visible note per group, including groups with a mix of known and missing locations.</summary>
    public string LocationHint { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The header button's name: the header and whether the rows show.</summary>
    public string ToggleName => Header + (LocationHint.Length > 0 ? ", " + LocationHint : string.Empty) + ", " + (IsExpanded ? Labels.GroupExpanded : Labels.GroupCollapsed);

    /// <summary>Collapses the group to its header, or shows its rows again.</summary>
    internal void Toggle()
    {
        (_unfolded, _revealed) = (!IsExpanded, false);
        OnChanged(nameof(IsExpanded));
        OnChanged(nameof(ToggleName));
    }

    /// <summary>Shows the rows while a filter or a search is on, without forgetting that the group was folded.</summary>
    /// <param name="revealed">True while the list is filtered.</param>
    internal void Reveal(bool revealed)
    {
        _revealed = revealed;
        OnChanged(nameof(IsExpanded));
        OnChanged(nameof(ToggleName));
    }

    /// <summary>Takes the rows as served, keeping the instances already shown.</summary>
    /// <param name="rows">The rows, in order.</param>
    internal void Show(IReadOnlyList<SessionRowViewModel> rows)
    {
        Patch.To(Rows, rows);
        OnChanged(nameof(Header));
        var missing = Rows.Count(r => !r.HasWhereValue);
        LocationHint = missing switch
        {
            0 => string.Empty,
            _ when missing == Rows.Count => "Session locations unavailable",
            1 => "1 location unavailable",
            _ => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{missing} locations unavailable"),
        };
        OnChanged(nameof(ToggleName));
    }
}
