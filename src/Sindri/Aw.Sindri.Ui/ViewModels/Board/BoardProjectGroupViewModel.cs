using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One collapsible Linear project group (or ungrouped section) on the board (issue 5253).</summary>
internal sealed class BoardProjectGroupViewModel(string groupId, string? projectKey) : ObservableObject
{
    internal const string UngroupedId = "__ungrouped__";
    private readonly List<BoardCardViewModel> _all = [];
    private BoardProjectGroupView _served = new(projectKey, Name: null, [], [], OpenCards: 0, DoneCards: 0, MergedPrs: 0, BlockedDecisions: 0);

    public string GroupId { get; } = groupId;
    public string? ProjectKey { get; } = projectKey;
    public bool IsUngrouped => ProjectKey is null;
    public string DisplayName { get; private set => Set(ref field, value); } = string.Empty;
    public bool IsCollapsed { get; private set => Set(ref field, value); }
    public bool IsExpanded => !IsCollapsed;
    public string FoldGlyph => IsCollapsed ? "▸" : "▾";
    public string AccessibleName { get; private set => Set(ref field, value); } = string.Empty;
    public int OpenCards => _served.OpenCards;
    public int DoneCards => _served.DoneCards;
    public int MergedPrs => _served.MergedPrs;
    public int BlockedDecisions => _served.BlockedDecisions;
    public int ProofGaps => _served.ProofGaps;
    public int? OutstandingRequirements => _served.OutstandingRequirements;
    public IReadOnlyList<BoardChip> Chips { get; private set => Set(ref field, value); } = [];
    public Uri? Link { get; private set => Set(ref field, value); }
    public bool CanOpenLink => Link is not null;
#pragma warning disable CA1822, MA0041 // fixed word is a property because the view binds it
    public string OpenLinkText => Labels.BoardProjectOpenLink;
#pragma warning restore CA1822, MA0041
    public ObservableCollection<BoardCardViewModel> Cards { get; } = [];

    internal void Show(BoardProjectGroupView served, string displayName, IReadOnlyList<BoardCardViewModel> cards, bool collapsed, (bool Radar, string? Query) filter)
    {
        (_served, DisplayName, Link) = (served, displayName, BoardText.HttpsLink(served.Url));
        OnChanged(nameof(CanOpenLink));
        Chips = [.. new (bool On, string Text, BoardTone Tone)[] { (served.OpenCards > 0, Labels.BoardProjectOpen(served.OpenCards), BoardTone.Neutral), (served.BlockedDecisions > 0, Labels.BoardProjectBlocked(served.BlockedDecisions), BoardTone.Waiting), (served.ProofGaps > 0, Labels.BoardProjectProofGaps(served.ProofGaps), BoardTone.Error), (served.OutstandingRequirements is > 0, Labels.BoardProjectOpenReqs(served.OutstandingRequirements ?? 0), BoardTone.Neutral), (served.MergedPrs > 0, Labels.BoardProjectMergedPrs(served.MergedPrs), BoardTone.Ok), (served.MergedPrs == 0 && served.DoneCards > 0, Labels.BoardProjectDone(served.DoneCards), BoardTone.Ok) }.Where(static x => x.On).Select(static x => new BoardChip(x.Text, x.Tone))];
        _all.Clear();
        _all.AddRange(cards);
        SetCollapsed(collapsed);
        Filter(filter.Radar, filter.Query);
    }

    internal void SetCollapsed(bool collapsed)
    {
        IsCollapsed = collapsed;
        OnChanged(nameof(IsExpanded));
        OnChanged(nameof(FoldGlyph));
        AccessibleName = Labels.BoardProjectGroupName(DisplayName, Cards.Count, IsCollapsed);
    }

    internal void Filter(bool leftBehindOnly, string? searchQuery)
    {
        Patch.To(Cards, [.. _all.Where(c => (!leftBehindOnly || c.IsLeftBehind) && c.MatchesFilter(searchQuery))]);
        AccessibleName = Labels.BoardProjectGroupName(DisplayName, Cards.Count, IsCollapsed);
    }
}
