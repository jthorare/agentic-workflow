using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Graph.Blocks;

[Lane(TestLane.Unit)]
public sealed class BoardCardBlockTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly ViewsHarness _h = new();

    [Fact]
    public async Task Reads_the_latest_projected_card_and_board_including_title()
    {
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Private", ["Todo", "Done"], "owner/app"));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Ship login fix", "ENG-123", PrimaryPr: null));
        var block = new BoardCardBlock(_h.Views, _h.Slice.Store, _h.Progress);
        var context = BlockFakes.Context(new JsonObject { ["cardId"] = _card.Value });
        var initial = await block.Execute(context, Token);
        Assert.Null(initial.Value.Outputs["snapshot"]!["primaryPr"]);
        Assert.Equal("Ship login fix", initial.Value.Outputs["title"]!.GetValue<string>());
        await _h.Fold(EventTypes.BoardCardPrBound, new BoardCardPrBound(_card, "owner/app#42", Version: 2));
        await _h.Fold(EventTypes.BoardCardLinked, new BoardCardLinked(_card, BoardCardLinkKind.Evidence, "pre-scoped:https://github.com/owner/app/issues/1", "owner"));
        await _h.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(_card, HandsOff: true, Version: 3));

        var read = await block.Execute(context, Token);

        var fields = read.Value.Outputs;
        var snapshot = fields["snapshot"];
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"cardId":"crd-1","boardId":"brd-1","boardRepo":"owner/app","title":"Ship login fix","column":"Todo","handsOff":true,"notes":null,"priority":null,"due":null,"labels":null,"version":3,"issueKey":"ENG-123","primaryPr":"owner/app#42","primaryPrState":null,"links":[{"kind":"pr","reference":"owner/app#42","primary":true,"from":null},{"kind":"evidence","reference":"pre-scoped:https://github.com/owner/app/issues/1","primary":false,"from":"owner"}]}"""),
            snapshot));
        // why: the outputs are the snapshot's fields and these three, so a new card field needs no new number here
        Assert.Equal(
            snapshot!.AsObject().Select(static f => f.Key).Append("snapshot").Append("issueBody").Append("issueBodyState").Order(StringComparer.Ordinal),
            fields.Select(static f => f.Key).Order(StringComparer.Ordinal),
            StringComparer.Ordinal);
        foreach (var field in snapshot!.AsObject())
        {
            Assert.True(JsonNode.DeepEquals(fields[field.Key], field.Value));
        }
    }

    [Theory]
    [InlineData(true, "merged")]
    [InlineData(false, "closed")]
    public async Task Says_whether_the_primary_pull_request_merged_or_closed(bool merged, string expected)
    {
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Private", ["Todo"], "owner/app"));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Ship login fix", "ENG-123", "owner/app#42"));
        var block = new BoardCardBlock(_h.Views, _h.Slice.Store, _h.Progress, new FakeOpenPrIndex().Answer(("owner/app#42", merged)));

        var read = await block.Execute(BlockFakes.Context(new JsonObject { ["cardId"] = _card.Value }), Token);

        Assert.Equal(expected, read.Value.Outputs["primaryPrState"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_committed_pause_must_be_projected_before_the_card_can_be_returned(bool catchUp)
    {
        var slice = _h.Slice;
        var lease = await slice.HoldLease();
        var created = new BoardCreated(_board, "Work", ["Todo"], Repo: null);
        var added = new BoardCardAdded(_card, _board, "Todo", "Private", IssueKey: null, PrimaryPr: null);
        var paused = new BoardCardFlagsSet(_card, HandsOff: true, Version: 2);
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardCreated, created, "board"), lease, Token)).Value;
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardCardAdded, added, "card"), lease, Token)).Value;
        await _h.Apply((await slice.Store.ReadAfter(0, 2, Token)).Value);
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardCardFlagsSet, paused, "pause"), lease, Token)).Value;

        var block = new BoardCardBlock(_h.Views, slice.Store, _h.Progress);
        var pending = block.Execute(BlockFakes.Context(new JsonObject { ["cardId"] = _card.Value }), Token).AsTask();
        Assert.False(pending.IsCompleted);
        if (catchUp)
        {
            await _h.Apply((await slice.Store.ReadAfter(2, 1, Token)).Value);
            Assert.True((await pending).Value.Outputs["handsOff"]!.GetValue<bool>());
        }
        else
        {
            slice.Clock.Advance(TimeSpan.FromSeconds(3));
            Assert.Equal("SND-API-011", (await pending).Error.Code);
        }
    }

    [Fact]
    public async Task A_rebuild_refuses_even_a_card_still_present_in_the_store()
    {
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo"], Repo: null));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Private", IssueKey: null, PrimaryPr: null));
        var block = new BoardCardBlock(_h.Views, _h.Slice.Store, _h.Progress);
        var context = BlockFakes.Context(new JsonObject { ["cardId"] = _card.Value });
        var before = await block.Execute(context, Token);
        Assert.Null(before.Value.Outputs["boardRepo"]);
        Assert.Null(before.Value.Outputs["issueKey"]);

        _ = await _h.Views.Reset([], 1, _h.Slice.Clock.GetUtcNow(), 2, Token);

        Assert.Equal("SND-API-010", (await block.Execute(context, Token)).Error.Code);   // why: the engine waits for this code and runs the step again
    }

    [Fact]
    public async Task Invalid_unknown_or_orphaned_cards_stop_the_step()
    {
        var block = new BoardCardBlock(_h.Views, _h.Slice.Store, _h.Progress);
        Assert.Empty(block.CheckConfig(new JsonObject { ["cardId"] = "{{trigger.payload.cardId}}" }));
        Assert.NotEmpty(block.CheckConfig(new JsonObject { ["cardId"] = "../invalid" }));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Private", IssueKey: null, PrimaryPr: null));
        foreach (var id in new[] { "../invalid", "missing", _card.Value })
        {
            var read = await block.Execute(BlockFakes.Context(new JsonObject { ["cardId"] = id }), Token);
            Assert.True(read.IsError);
        }
    }
}
