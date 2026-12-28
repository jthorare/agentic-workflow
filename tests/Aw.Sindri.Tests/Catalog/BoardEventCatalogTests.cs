using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Tests.Catalog;

/// <summary>The board, session-link and worktree event types (boards spec, views.db 0018) and the four card events of issue 5247 in the event catalog: public with ids only, each invalidating the boards view.</summary>
public sealed class BoardEventCatalogTests
{
    private static readonly string[] _types =
    [
        "board.created", "board.card.added", "board.card.moved", "board.card.pr.bound", "board.card.flags.set", "board.card.removed", "board.pr.closed",
        "session.linked", "session.unlinked", "worktree.tracked", "worktree.pr.bound", "worktree.released", "collision.detected",
        "board.card.updated", "board.card.linked", "board.card.link.conflicted", "board.card.reopened", "board.card.merged", "board.card.merge.unanswered",
        "board.card.reply.requested", "board.card.replied", "board.card.reply.rejected", "board.card.reply.reconciled",
    ];

    // the writes that only bump a card's version share one key per version, so two of them at one version can't both be recorded (boards spec REQ-9);
    // board.card.reopened carries the revert key for automated reopens (#5247) and the shared version key for manual reopens
    private static readonly string[] _versioned = ["board.card.moved", "board.card.pr.bound", "board.card.flags.set"];

    /// <summary>The seventeen type names.</summary>
    public static TheoryData<string> Types => [.. _types];

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(Types))]
    public void Board_events_are_public_with_ids_only_and_invalidate_the_boards_view(string type)
    {
        var entry = Assert.Single(EventCatalog.All, e => e.Type == type);

        Assert.True(entry.Public);   // the public form carries the board and card ids; titles, paths and branches stay in the ledger
        Assert.Equal(typeof(BoardEventPublic), entry.PublicPayload);
        Assert.Equal([ApiViews.Boards], entry.Invalidates);
        Assert.StartsWith(_versioned.Contains(type, StringComparer.Ordinal) ? "board.card:<card>:v" : type + ":", entry.KeyShape, StringComparison.Ordinal);
        if (string.Equals(type, EventTypes.BoardCardReopened, StringComparison.Ordinal))
        {
            Assert.Contains("board.card:<card>:v", entry.KeyShape, StringComparison.Ordinal);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Boards_is_an_api_view() => Assert.Contains(ApiViews.Boards, ApiViews.All, StringComparer.Ordinal);
}
