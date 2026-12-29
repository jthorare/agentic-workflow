using System.Text.Json.Nodes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A workflow's 'board_card_move' step starts what the column starts, as a person's move does.</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_workflows_move_sends_the_columns_skill_once_as_service_workflow()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("fix-bug", ColumnSkillInput.Ticket));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var block = new BoardCardMoveBlock(WorkflowWriter(rig));
        var config = new JsonObject { ["cardId"] = card.Id.Value, ["column"] = Doing };

        var moved = await block.Execute(BlockFakes.Context(config), Token);
        await rig.CatchUp();
        var again = await block.Execute(BlockFakes.Context(config), Token);

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        Assert.True(moved.Value.Outputs["changed"]!.GetValue<bool>());
        Assert.False(again.Value.Outputs["changed"]!.GetValue<bool>());
        var sent = Assert.Single(rig.Columns.Sent);
        Assert.Equal((card.Id, "fix-bug"), (sent.Card, sent.Skill));
        var line = Assert.Single(rig.Harness.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardMoved);
        Assert.Equal("service:workflow", line.Envelope.Actor);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_workflows_move_starts_the_columns_workflow()
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, "bug-to-pr"), Token)).Value;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        var moved = await WorkflowWriter(rig).MoveCard(new BoardCardToMove(card.Id, Doing), Token);

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        _ = Assert.Single(rig.Starter.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_workflow_neither_moves_nor_starts_a_hands_off_card()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("fix-bug"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Mine", "ENG-12");
        using (rig.Harness.Boards.Human())
        {
            _ = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true), Token)).Value;
        }

        await rig.CatchUp();
        var refused = await WorkflowWriter(rig).MoveCard(new BoardCardToMove(card.Id, Doing), Token);

        Assert.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);
        Assert.Empty(rig.Columns.Sent);
        Assert.Equal(0, rig.Harness.Count(EventTypes.BoardCardMoved));
    }

    private static WorkflowBoardWriter WorkflowWriter(Rig rig) => BoardWriteBlocksTests.Writer(rig.Harness, rig.Gate);
}
