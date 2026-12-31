using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Columns with skills that send a card round, and a column with a workflow and a skill (issue 6782).</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_moves_the_card_round_two_skill_columns_is_stopped_with_auto_move_off()
    {
        var (rig, card) = await TwoSkillColumns();

        foreach (var column in (string[])["In Review", Doing, "In Review", Doing])
        {
            await Move(rig, card, column, rig.Harness.Boards.Session);
        }

        Assert.Equal(3, rig.Columns.Sent.Count);   // the person's entry, and each column once for the session
        Assert.Equal(BoardAutoMoveReasons.ChainStopped, (await rig.Harness.Detail(card)).Card.AutoMove?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_persons_own_moves_round_two_skill_columns_are_never_stopped()
    {
        var (rig, card) = await TwoSkillColumns();

        foreach (var column in (string[])["In Review", Doing, "In Review", Doing])
        {
            await HumanMove(rig, card, column);
        }

        Assert.Equal(5, rig.Columns.Sent.Count);
        var shown = (await rig.Harness.Detail(card)).Card.AutoMove;
        Assert.Equal("column-skill", shown?.Reason);   // the column's line, never ChainStopped
        Assert.Equal("1 of 1: review", shown?.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_column_with_a_workflow_and_a_skill_starts_the_run_before_it_sends_the_line()
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(Enter(Doing, destination: null), Token)).Value;
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var runsAtSend = -1;
        rig.Columns.OnSend = () => runsAtSend = rig.Starter.Started.Count;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        await HumanMove(rig, card.Id, Doing);

        Assert.Equal(1, runsAtSend);
        _ = Assert.Single(rig.Columns.Sent);
    }

    // why: each column has a skill, the board's Auto-move is off, and a person put the card into the first one
    private static async Task<(Rig Rig, BoardCardId Card)> TwoSkillColumns()
    {
        var rig = await Rig.Start();
        foreach (var column in (string[])[Doing, "In Review"])
        {
            _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, column, BoardBindingRules.EventEnter, Workflow: null, Skills: [new BoardColumnSkill("review")]), Token)).Value;
        }

        _ = (await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: false), Token)).Value;
        await rig.CatchUp();
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        await HumanMove(rig, card.Id, Doing);
        return (rig, card.Id);
    }
}
