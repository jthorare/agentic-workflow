using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Tests.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The workflow block board_card (PR 5272) reads a card the new writer made, not only the cards its own tests fold by hand (issue 5247).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardBlockReadsWrittenCardTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_block_reads_the_card_the_writer_made_and_what_a_link_changes()
    {
        var h = await BoardCardsHarness.Start();
        // why: the harness's issue ids are uuids
        var written = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(BoardCardsHarness.Issue, "acme")!, "Login times out", "AW-12"), Token)).Value;
        await h.Boards.CatchUp();
        var block = new BoardCardBlock(h.Boards.Views.Views, h.Boards.Slice.Store, h.Boards.Views.Progress);
        var context = BlockFakes.Context(new JsonObject { ["cardId"] = written.Card.Id.Value });

        var first = (await block.Execute(context, Token)).Value.Outputs;
        _ = (await h.Cards().Link(new BoardCardLinking(written.Card.Id, BoardCardLinkKind.Pr, "jthorare/agentic-workflow#101", Primary: true), Token)).Value;
        await h.Boards.CatchUp();
        var linked = (await block.Execute(context, Token)).Value.Outputs;

        Assert.Equal((written.Card.Id.Value, BoardCardsHarness.Work.Value, "AW-12", 1L), (first["cardId"]!.GetValue<string>(), first["boardId"]!.GetValue<string>(), first["issueKey"]!.GetValue<string>(), first["version"]!.GetValue<long>()));
        Assert.Null(first["primaryPr"]);
        Assert.Equal(("jthorare/agentic-workflow#101", 2L, written.Card.Column), (linked["primaryPr"]!.GetValue<string>(), linked["version"]!.GetValue<long>(), linked["column"]!.GetValue<string>()));

        var byPr = (await block.Execute(BlockFakes.Context(new JsonObject { ["pr"] = "jthorare/agentic-workflow#101" }), Token)).Value.Outputs;
        Assert.Equal((written.Card.Id.Value, "AW-12"), (byPr["cardId"]!.GetValue<string>(), byPr["issueKey"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Details_saved_on_a_card_reach_the_block_and_keep_its_version()
    {
        var h = await BoardCardsHarness.Start();
        var written = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(BoardCardsHarness.Issue, "acme")!, "Login times out", "AW-12"), Token)).Value;
        await h.Boards.CatchUp();
        var details = h.Cards();

        var first = (await details.SetDetails(new BoardCardDetailing(written.Card.Id, Notes: "already scoped", Priority: "High", Due: "Friday", Labels: "auth"), Token)).Value;
        await h.Boards.CatchUp();
        var again = (await details.SetDetails(new BoardCardDetailing(written.Card.Id, Notes: "already scoped"), Token)).Value;
        _ = (await details.SetDetails(new BoardCardDetailing(written.Card.Id, Labels: string.Empty), Token)).Value;
        await h.Boards.CatchUp();
        var block = new BoardCardBlock(h.Boards.Views.Views, h.Boards.Slice.Store, h.Boards.Views.Progress);
        var outputs = (await block.Execute(BlockFakes.Context(new JsonObject { ["cardId"] = written.Card.Id.Value }), Token)).Value.Outputs;

        Assert.Equal((true, false), (first.Changed, again.Changed));
        Assert.Equal(("already scoped", "High", "Friday", 1L), (outputs["notes"]!.GetValue<string>(), outputs["priority"]!.GetValue<string>(), outputs["due"]!.GetValue<string>(), outputs["version"]!.GetValue<long>()));
        Assert.Null(outputs["labels"]);
        Assert.Equal("already scoped", outputs["snapshot"]!["notes"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_card_from_events_without_the_new_fields_projects_as_before()
    {
        var h = await BoardCardsHarness.Start();
        var written = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(BoardCardsHarness.Issue, "acme")!, "Login times out", "AW-12"), Token)).Value;
        await h.Boards.CatchUp();

        var row = (await h.Boards.Views.Views.Get<BoardCardRow>(ViewNames.BoardCards, written.Card.Id.Value, Token)).Value!;

        Assert.Equal((null, null, null, null, 1L), (row.Notes, row.Priority, row.Due, row.Labels, row.Version));
    }
}
