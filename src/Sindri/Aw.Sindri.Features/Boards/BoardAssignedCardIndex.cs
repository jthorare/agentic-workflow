using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Finds the card a board already holds for an assigned issue.</summary>
internal sealed class BoardAssignedCardIndex
{
    private readonly Dictionary<string, List<BoardCardRow>> _byIssue;
    private readonly Dictionary<string, BoardCardRow> _byKey;

    private BoardAssignedCardIndex(Dictionary<string, List<BoardCardRow>> byIssue, Dictionary<string, BoardCardRow> byKey)
    {
        _byIssue = byIssue;
        _byKey = byKey;
    }

    /// <summary>Indexes the board's cards.</summary>
    internal static BoardAssignedCardIndex Of(IReadOnlyCollection<BoardCardRow> cards)
    {
        // why: matched by the issue's uuid, so a card added by hand keeps its links, even one whose id predates the derived ids
        var byIssue = cards
            .Where(static c => c.Source?.Kind == BoardCardSource.Linear)
            .GroupBy(static c => c.Source!.Identity, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static g => g.Key, static g => g.OrderBy(static c => c.Archived).ThenBy(static c => c.UpdatedAt).ThenBy(static c => c.Id.Value, StringComparer.Ordinal).ToList(), StringComparer.OrdinalIgnoreCase);
        // why: a manual or agent-bound card for the same issue key is that issue's card; a second one is never added
        var byKey = cards
            .Where(static c => c.Source?.Kind != BoardCardSource.Linear && c.IssueKey is not null)
            .GroupBy(static c => c.IssueKey!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static g => g.Key, static g => g.OrderBy(static c => c.Archived).ThenByDescending(static c => c.UpdatedAt).ThenBy(static c => c.Id.Value, StringComparer.Ordinal).First(), StringComparer.OrdinalIgnoreCase);
        return new BoardAssignedCardIndex(byIssue, byKey);
    }

    /// <summary>The Linear card of this issue (the derived id first), else a card holding its key; null when the board has neither.</summary>
    internal BoardCardRow? Find(string identity, BoardCardId derived, string identifier) =>
        _byIssue.TryGetValue(identity, out var held) ? held.Find(c => c.Id == derived) ?? held[0] : _byKey.GetValueOrDefault(identifier);
}
