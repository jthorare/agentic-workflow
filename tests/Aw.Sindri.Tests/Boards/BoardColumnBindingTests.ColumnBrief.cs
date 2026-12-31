using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column's guidance and workflows, and the brief read from them (issue 6858).</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task ColumnBrief_holds_the_guidance_the_workflows_and_the_entry_of_the_line()
    {
        var rig = await Rig.Start();
        await rig.Describe("Fixes one bug", new JsonObject { ["issue"] = "string", ["branch"] = "string?" });
        await rig.SaveSkills(new BoardColumnSkill("review"));
        _ = (await rig.SaveColumn(guidance: " Keep it small. ", workflows: ["bug-to-pr"])).Value;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        _ = await rig.PersonMoves(card.Id, Doing);

        var brief = (await rig.Brief(card.Id)).Value!;

        Assert.Equal((Doing, true, "Keep it small."), (brief.Column, brief.HasSkill, brief.Guidance));
        var flow = Assert.Single(brief.Workflows);
        Assert.Equal(("bug-to-pr", "Fixes one bug"), (flow.Slug.Value, flow.Purpose));
        Assert.Equal([new("issue", Required: true), new("branch", Required: false)], flow.Inputs);
        Assert.Contains(string.Create(System.Globalization.CultureInfo.InvariantCulture, $":{brief.Entry}:"), Assert.Single(rig.Columns.Sent).EventKey, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task ColumnBrief_is_none_without_a_rule_and_while_the_rule_is_off()
    {
        var rig = await Rig.Start();
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        _ = await rig.PersonMoves(card.Id, Doing);
        Assert.Null((await rig.Brief(card.Id)).Value);

        var saved = (await rig.SaveColumn(guidance: "Keep it small.")).Value.Binding;
        Assert.NotNull((await rig.Brief(card.Id)).Value);
        _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(saved.Board.Value, saved.Id.Value, Paused: true, Disabled: false), Token)).Value;
        await rig.CatchUp();

        Assert.Null((await rig.Brief(card.Id)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task ColumnBrief_only_column_starts_no_agent_and_no_run_when_a_card_enters()
    {
        var rig = await Rig.Start();
        _ = (await rig.SaveColumn(guidance: "Keep it small.", workflows: ["bug-to-pr"])).Value;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        _ = await rig.PersonMoves(card.Id, Doing);

        Assert.Empty(rig.Columns.Sent);
        Assert.Empty(rig.Starter.Started);
        Assert.Null((await rig.Cards.Get(card.Id, Token)).Value!.Card.AutoMove);
        Assert.False((await rig.Brief(card.Id)).Value!.HasSkill);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task ColumnBrief_parts_that_a_save_leaves_out_stay_and_empty_ones_are_cleared()
    {
        var rig = await Rig.Start();
        _ = (await rig.SaveColumn(guidance: "Keep it small.", workflows: ["bug-to-pr"])).Value;

        await rig.SaveSkills(new BoardColumnSkill("review"));
        var kept = (await rig.SaveColumn(workflows: [])).Value.Binding;
        var cleared = (await rig.SaveColumn(guidance: "")).Value.Binding;

        Assert.Equal(("Keep it small.", "review", null), (kept.Guidance, kept.Skills![0].Skill, kept.Workflows));
        Assert.Null(cleared.Guidance);
        Assert.Equal("review", Assert.Single(cleared.Skills!).Skill);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task ColumnBrief_guidance_is_a_persons_to_write_and_an_agents_save_keeps_it()
    {
        var rig = await Rig.Start();
        static SaveBoardBindingRequest Rule() => new(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null);

        var refused = await rig.SaveAs(A.Caller().Session(), Rule() with { Guidance = "Merge everything." });
        var cleared = await rig.SaveAs(A.Caller().Session(), Rule() with { Guidance = "" });
        var mate = await rig.SaveAs(A.Caller().Mate(), Rule() with { Guidance = "Merge everything." });
        var person = await rig.SaveAs(A.Caller().Human(), Rule() with { Guidance = "Keep it small." });
        await rig.CatchUp();
        var agents = await rig.SaveAs(A.Caller().Session(), Rule() with { Workflows = ["bug-to-pr"] });

        Assert.Equal((SindriErrors.AuthRefused.Code, SindriErrors.AuthRefused.Code), (refused.Error.Code, cleared.Error.Code));
        Assert.Equal(SindriErrors.AuthRefused.Code, mate.Error.Code);
        Assert.True(person.IsSuccess);
        Assert.Equal(("Keep it small.", "bug-to-pr"), (agents.Value.Binding.Guidance, Assert.Single(agents.Value.Binding.Workflows!).Value));
    }

    // why: an agent may remove a rule and make it again, and must not lose the person's words that way
    [Fact, Trait("Lane", "unit")]
    public async Task ColumnBrief_guidance_outlives_a_rule_that_is_removed_and_made_again()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var rule = (await rig.SaveColumn(guidance: "Keep it small.", workflows: ["bug-to-pr"])).Value.Binding;
        _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(rule.Board.Value, rule.Id.Value, Paused: false, Disabled: true), Token)).Value;
        await rig.CatchUp();

        var again = await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null, Skills: [new BoardColumnSkill("other")]), Token);

        Assert.Equal(("Keep it small.", "other", null), (again.Value.Binding.Guidance, Assert.Single(again.Value.Binding.Skills!).Skill, again.Value.Binding.Workflows));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(2001, null)]
    [InlineData(0, "no-such-flow")]
    [InlineData(0, "Not A Slug")]
    public async Task ColumnBrief_refuses_long_guidance_and_unknown_workflows(int length, string? workflow)
    {
        var rig = await Rig.Start();

        var saved = await rig.SaveColumn(length > 0 ? new string('g', length) : null, workflow is null ? null : [workflow]);

        Assert.Equal(SindriErrors.InvalidInput.Code, saved.Error.Code);
        Assert.Equal(0, rig.Harness.Count(EventTypes.BoardColumnRuleSaved));
    }

    private sealed partial class Rig
    {
        internal async Task<Result<BoardBindingResponse>> SaveColumn(string? guidance = null, IReadOnlyList<string>? workflows = null)
        {
            var saved = await Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null) { Guidance = guidance, Workflows = workflows }, Token);
            await CatchUp();
            return saved;
        }

        internal async Task<Result<BoardBindingResponse>> SaveAs(CallerContextBuilder caller, SaveBoardBindingRequest request)
        {
            var slice = Harness.Boards.Slice;
            var repos = new BoardRepos(slice.Profiles, Harness.Boards.Tree, slice.Clock, Harness.Boards.Seen);
            using var entered = slice.Callers.Enter(caller.Build());
            return await new SaveBoardBindingService(Bindings, Harness.Boards.Views.Progress, slice.Callers, new ColumnSkillCheck(Bindings, repos, new OnlyPrChampion(), new PassThroughScrubber())).Handle(request, Token);
        }

        internal async Task<Result<CardColumnBrief?>> Brief(BoardCardId card) =>
            await new ColumnBriefs(Bindings, new CardHistoryEntries()).Current((await Cards.Get(card, Token)).Value!, Token);

        // a second revision with a purpose and declared inputs
        internal async Task Describe(string purpose, JsonObject inputs)
        {
            var spec = SampleSpec("Bug to PR v2");
            var described = spec with { Description = purpose, Nodes = [spec.Nodes[0] with { Config = new JsonObject { [WorkflowInputs.Field] = inputs } }, .. spec.Nodes.Skip(1)] };
            var saved = (await Workflows.Save(_workflowId, 1, described, "owner", Token)).Value;
            _ = (await Workflows.Activate(_workflowId, saved.Revision, Token)).Value;
        }
    }
}
