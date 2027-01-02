using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The card decisions with no I/O (issue 5247): the derived id, the link target, where a reopened card goes and which PR a revert PR's branch names.</summary>
public sealed class BoardCardRulesTests
{
    private const string Issue = "6F1C2A34-0B5D-4C8E-9A71-2D3E4F5A6B7C";
    private static readonly BoardId _board = BoardId.From("brd-1");

    [Fact, Trait("Lane", "unit")]
    public void A_card_id_comes_from_the_board_and_the_source_alone()
    {
        // why: the constant is a uuid
        var source = BoardCardIds.Linear(Issue)!;
        var id = BoardCardIds.For(_board, source);

        Assert.Equal(id, BoardCardIds.For(_board, BoardCardIds.Linear("linear:issue/" + Issue.ToLowerInvariant(), "acme")!));   // the record key, another spelling and a workspace name the same work
        Assert.Matches("^crd_[0-9a-f]{32}$", id.Value);
        Assert.NotEqual(id, BoardCardIds.For(BoardId.From("brd-2"), source));
        Assert.NotEqual(id, BoardCardIds.For(_board, BoardCardIds.Local(Issue)));
        Assert.Equal(Issue.ToLowerInvariant(), source.Identity);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("AW-12")]
    [InlineData("")]
    [InlineData("linear:issue/AW-12")]
    [InlineData(null)]
    public void An_issue_key_is_not_an_identity(string? issue) => Assert.Null(BoardCardIds.Linear(issue));

    [Fact, Trait("Lane", "unit")]
    public void Local_work_gets_one_id_per_key()
    {
        var first = BoardCardIds.Local("cmd-1");

        Assert.Equal(first, BoardCardIds.Local("cmd-1"));
        Assert.NotEqual(first.Identity, BoardCardIds.Local("cmd-2").Identity, StringComparer.Ordinal);
        Assert.Matches("^loc_[0-9a-f]{32}$", first.Identity);
        Assert.Equal(BoardCardSource.Local, first.Kind);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(BoardCardLinkKind.Pr, " JThorare/Agentic-Workflow#42 ", "pr:jthorare/agentic-workflow#42")]
    [InlineData(BoardCardLinkKind.Run, "run_1", "run:run_1")]
    [InlineData(BoardCardLinkKind.Branch, "o/r:fix/x", "branch:o/r:fix/x")]
    [InlineData(BoardCardLinkKind.Pr, "o/r#0", null)]
    [InlineData(BoardCardLinkKind.Session, " ", null)]
    [InlineData(BoardCardLinkKind.Evidence, "two\nlines", null)]
    public void A_target_names_the_kind_and_the_reference(BoardCardLinkKind kind, string reference, string? target) => Assert.Equal(target, BoardCardTarget.Of(kind, reference));

    [Theory, Trait("Lane", "unit")]
    [InlineData("Done", "In Progress")]
    [InlineData("In Review", "In Review")]
    [InlineData("To Do", "To Do")]
    public void A_reopened_card_leaves_the_last_column_only(string current, string expected) => Assert.Equal(expected, BoardCardRules.ReopenColumn(DefaultBoard.Columns, current));

    [Fact, Trait("Lane", "unit")]
    public void A_board_with_no_in_progress_column_reopens_into_its_first() => Assert.Equal("Inbox", BoardCardRules.ReopenColumn(["Inbox", "Shipped"], "Shipped"));

    [Theory, Trait("Lane", "unit")]
    [InlineData("revert-42-fix/login", "o/r#42")]
    [InlineData("revert-42", null)]
    [InlineData("fix/revert-42-x", null)]
    [InlineData("revert-x-fix", null)]
    [InlineData(null, null)]
    public void A_revert_pr_names_the_pr_it_reverts_in_its_branch(string? headRef, string? reverted) => Assert.Equal(reverted, BoardCardRules.RevertedPr("O/R", headRef));

    [Fact, Trait("Lane", "unit")]
    public void An_upsert_changes_a_card_only_when_its_title_or_key_differs()
    {
        var card = new BoardCardRow(BoardCardId.From("crd-1"), _board, "Done", "Title", "AW-12", "o/r#1", HandsOff: true, Version: 4, DateTimeOffset.UnixEpoch);

        Assert.Null(BoardCardRules.Update(card, "Title", "AW-12"));
        Assert.Null(BoardCardRules.Update(card, "Title", issueKey: null));   // no key sent keeps the card's
        Assert.Equal(("New", "AW-12", 4L), (BoardCardRules.Update(card, "New", issueKey: null)?.Title, BoardCardRules.Update(card, "New", issueKey: null)?.IssueKey, BoardCardRules.Update(card, "New", issueKey: null)?.Version));
        Assert.Equal("PLAT-7", BoardCardRules.Update(card, "Title", "PLAT-7")?.IssueKey);
    }
}
