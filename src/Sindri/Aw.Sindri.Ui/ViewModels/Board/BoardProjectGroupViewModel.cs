using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One collapsible Linear project group (or ungrouped section) on the board (issue 5253).</summary>
internal sealed class BoardProjectGroupViewModel : ObservableObject
{
    internal const string UngroupedId = "__ungrouped__";

    internal BoardProjectGroupViewModel(string groupId, string? projectKey)
    {
        GroupId = groupId;
        ProjectKey = projectKey;
    }

    public string GroupId { get; }

    public string? ProjectKey { get; }

    public bool IsUngrouped => ProjectKey is null;

    public string DisplayName { get; private set => Set(ref field, value); } = string.Empty;

    public bool IsCollapsed { get; private set => Set(ref field, value); }

    public bool IsExpanded => !IsCollapsed;

    public string FoldGlyph => IsCollapsed ? "▸" : "▾";

    public string AccessibleName { get; private set => Set(ref field, value); } = string.Empty;

    public int OpenCards { get; private set; }

    public int DoneCards { get; private set; }

    public int MergedPrs { get; private set; }

    public int BlockedDecisions { get; private set; }

    public int ProofGaps { get; private set; }

    public int? OutstandingRequirements { get; private set; }

    public IReadOnlyList<BoardChip> Chips { get; private set => Set(ref field, value); } = [];

    public Uri? Link { get; private set => Set(ref field, value); }

    public bool CanOpenLink => Link is not null;

    public ObservableCollection<BoardCardViewModel> Cards { get; } = [];

    public bool IsEmpty => Cards.Count == 0;
}
