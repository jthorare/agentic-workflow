using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column's own rule that pins a workflow beside its skills: the workflow runs first, and only its 'needs_skill' sends the skills.</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_combined_rule_is_one_rule_that_survives_a_rebuild_and_an_empty_workflow_clears_only_the_workflow()
    {
        var rig = await Rig.Start();
        _ = await SaveOk(rig, Combined() with { Guidance = "Look at the diff first.", Workflows = ["bug-to-pr"] });
        await rig.Restart();

        var rule = await Rule(rig);
        Assert.Equal(BoardBindingRules.IdFor(BoardCardsHarness.Bugs, Doing, BoardBindingRules.EventEnter, string.Empty), rule.Id);
        Assert.Equal(("bug-to-pr", 1, EnterWorkflowOrder.BeforeSkills), (rule.Workflow?.Value, rule.WorkflowRevision, rule.WorkflowOrder));
        Assert.StartsWith("sha256:", rule.SpecHash, StringComparison.Ordinal);

        _ = await SaveOk(rig, new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: string.Empty));

        var cleared = await Rule(rig);
        Assert.Equal((null, 0, null, null), (cleared.Workflow?.Value, cleared.WorkflowRevision, cleared.SpecHash, cleared.WorkflowOrder));
        Assert.Equal(("review", "Look at the diff first.", "bug-to-pr", "In Review"),
            (Assert.Single(cleared.Skills!).Skill, cleared.Guidance, Assert.Single(cleared.Workflows!).Value, cleared.OutcomeDestination));
    }

    // why: the app saves a column's skills without knowing of the workflow, and must not switch a gate off by that
    [Fact, Trait("Lane", "unit")]
    public async Task A_save_that_names_no_workflow_keeps_the_pinned_one_as_it_was_approved()
    {
        var rig = await Rig.Start();
        var inputs = new Dictionary<string, string>(StringComparer.Ordinal) { ["bug"] = "{{card.title}}" };
        _ = await SaveOk(rig, Combined() with { InputMap = inputs, MaxAutoEntries = 2, Filter = new BoardBindingFilter(IssueKeyPrefix: "ENG-") });
        var before = await Rule(rig);
        await rig.EditAndActivateWorkflow();

        await rig.SaveSkills(new BoardColumnSkill("prChampion"));

        var after = await Rule(rig);
        Assert.Equal("prChampion", Assert.Single(after.Skills!).Skill);
        Assert.Equal((before.Workflow, before.WorkflowRevision, before.SpecHash, before.WorkflowOrder, before.OutcomeDestination, before.MaxAutoEntries, before.Filter),
            (after.Workflow, after.WorkflowRevision, after.SpecHash, after.WorkflowOrder, after.OutcomeDestination, after.MaxAutoEntries, after.Filter));
        Assert.Equal(inputs, after.InputMap);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_enter_workflow_on_the_column_of_a_combined_rule_is_refused_from_either_side()
    {
        var rig = await Rig.Start();
        var alone = await SaveOk(rig, Enter(Doing, "In Review"));
        Assert.Equal(SindriErrors.InvalidInput.Code, (await rig.Bindings.Save(Combined(), Token)).Error.Code);

        _ = (await rig.Bindings.SetState(State(alone, paused: false) with { Disabled = true }, Token)).Value;
        await rig.CatchUp();
        _ = await SaveOk(rig, Combined());

        Assert.Equal(SindriErrors.InvalidInput.Code, (await rig.Bindings.Save(Enter(Doing, "In Review"), Token)).Error.Code);
        Assert.Equal(SindriErrors.InvalidInput.Code, (await rig.Bindings.SetState(State(alone, paused: false), Token)).Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("no-such-flow", null, false)]
    [InlineData(null, EnterWorkflowOrder.BeforeSkills, false)]   // an order with no workflow to order
    [InlineData(null, null, true)]                               // inputs with no workflow to take them
    [InlineData("", null, false)]                                // nothing to clear, and nothing else said
    public async Task A_combined_rule_that_cannot_work_is_not_saved(string? workflow, EnterWorkflowOrder? order, bool inputs)
    {
        var rig = await Rig.Start();

        var saved = await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, workflow,
            InputMap: inputs ? new Dictionary<string, string>(StringComparer.Ordinal) { ["a"] = "b" } : null,
            Skills: workflow is { Length: 0 } ? null : [new BoardColumnSkill("review")])
        { WorkflowOrder = order }, Token);

        Assert.True(saved.IsError);
        Assert.Equal(0, rig.Harness.Count(EventTypes.BoardColumnRuleSaved));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_revision_of_the_workflow_refuses_the_start_also_when_the_rule_has_skills()
    {
        var rig = await Rig.Start();
        _ = await SaveOk(rig, Combined());
        var rule = await Rule(rig);
        await rig.EditAndActivateWorkflow();
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        var entered = await rig.PersonMoves(card.Id, Doing);
        var decided = (await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(card.Id, entered.Version, BoardBindingRules.EventEnter, "To Do", Doing), Token)).Value;

        Assert.Equal((rule.Id.Value, SindriErrors.BoardBindingStale.Code), (Assert.Single(decided).BindingId, decided[0].Code));
        Assert.Empty(rig.Starter.Started);
        Assert.Empty(rig.Columns.Sent);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Activating_a_new_revision_re_pins_a_combined_rule_and_keeps_every_other_part()
    {
        var rig = await Rig.Start();
        var routes = new Dictionary<string, string>(StringComparer.Ordinal) { ["findings"] = "Drafts" };
        _ = await SaveOk(rig, Combined() with { OutcomeRoutes = routes, Guidance = "Words.", Workflows = ["bug-to-pr"], MemoryNames = ["agentic-workflow"], MemoryLimit = 3 });
        var before = await Rule(rig);

        Assert.Equal(1, (await rig.Bindings.RefreshForWorkflow(WorkflowSlug.From("bug-to-pr"), 2, "sha256:new", Token)).Value);
        await rig.CatchUp();

        var after = await Rule(rig);
        Assert.Equal((2, "sha256:new", before.Revision + 1), (after.WorkflowRevision, after.SpecHash, after.Revision));
        Assert.Equal(before.Skills, after.Skills);
        Assert.Equal(before.OutcomeRoutes, after.OutcomeRoutes);
        Assert.Equal(before.Workflows, after.Workflows);
        Assert.Equal(before.MemoryNames, after.MemoryNames);
        Assert.Equal((before.Guidance, before.MemoryLimit, before.WorkflowOrder, before.OutcomeDestination), (after.Guidance, after.MemoryLimit, after.WorkflowOrder, after.OutcomeDestination));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Entering_runs_only_the_workflow_and_needs_skill_sends_the_first_skill_once()
    {
        var (rig, card, run) = await CombinedRig(Combined());
        Assert.Empty(rig.Columns.Sent);

        await Ends(rig, run, "needs_skill");
        _ = await rig.Outcomes.Settle(run, Token);   // a retry of the finish step

        var sent = Assert.Single(rig.Columns.Sent);
        Assert.Equal((card.Id, "review"), (sent.Card, sent.Skill));
        Assert.EndsWith(":1:1", sent.EventKey, StringComparison.Ordinal);
        var decision = await Decision(rig, run);
        Assert.Equal((BoardAutoMoveReasons.NeedsSkill, false), (decision?.Reason, decision?.Moved));
        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal((Doing, BoardAutoMoveReasons.ColumnSkill), (shown.Column, shown.AutoMove?.Reason));   // the skill's own line stays on the card
    }

    // why: a skill goes out whatever Auto-move says, so the workflow in front of it must not need Auto-move either
    [Fact, Trait("Lane", "unit")]
    public async Task Needs_skill_sends_the_skill_with_auto_move_off_and_no_outcome_column()
    {
        var (rig, _, run) = await CombinedRig(Combined() with { OutcomeDestination = null }, autoMove: false);

        await Ends(rig, run, "needs_skill");

        _ = Assert.Single(rig.Columns.Sent);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("done", "In Review", BoardAutoMoveReasons.Moved)]
    [InlineData("stopped", Doing, BoardAutoMoveReasons.NotDone)]
    [InlineData("nothing", Doing, BoardAutoMoveReasons.NotDone)]
    public async Task Only_done_advances_the_card_and_neither_word_sends_a_skill(string kind, string column, string reason)
    {
        var (rig, card, run) = await CombinedRig(Combined());

        await Ends(rig, run, kind);

        Assert.Equal(column, (await rig.Harness.Detail(card.Id)).Card.Column);
        var decision = await Decision(rig, run);
        Assert.Equal((reason, reason == BoardAutoMoveReasons.Moved), (decision?.Reason, decision?.Moved));
        Assert.Empty(rig.Columns.Sent);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("done", BoardAutoMoveReasons.OutcomeStays)]
    [InlineData("stopped", BoardAutoMoveReasons.NotDone)]
    public async Task A_workflow_that_ends_on_a_rule_with_no_outcome_column_says_why_the_card_stays(string kind, string reason)
    {
        var (rig, card, run) = await CombinedRig(Combined() with { OutcomeDestination = null });

        await Ends(rig, run, kind);

        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal((Doing, reason), (shown.Column, shown.AutoMove?.Reason));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("moved away", BoardAutoMoveReasons.MovedByPerson)]
    [InlineData("moved and back", BoardAutoMoveReasons.MovedByPerson)]
    [InlineData("hands-off", BoardAutoMoveReasons.HandsOff)]
    [InlineData("paused", BoardAutoMoveReasons.BindingChanged)]
    public async Task Needs_skill_sends_nothing_when_the_card_or_the_rule_changed_during_the_run(string change, string reason)
    {
        var (rig, card, run) = await CombinedRig(Combined());
        switch (change)
        {
            case "moved away":
                _ = await HumanMoveOnly(rig, card.Id, "To Do");
                break;
            case "moved and back":
                _ = await HumanMoveOnly(rig, card.Id, "To Do");
                _ = await HumanMoveOnly(rig, card.Id, Doing);
                break;
            case "hands-off":
                _ = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true, (await rig.Harness.Detail(card.Id)).Card.Version), Token)).Value;
                break;
            default:
                _ = (await rig.Bindings.SetState(State(await Rule(rig), paused: true), Token)).Value;
                break;
        }

        await rig.CatchUp();
        await Ends(rig, run, "needs_skill");

        Assert.Empty(rig.Columns.Sent);
        Assert.Equal(reason, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_skills_only_move_starts_no_workflow_and_sends_the_skill()
    {
        var rig = await Rig.Start();
        _ = await SaveOk(rig, Combined());
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var moved = (await rig.Cards.Move(new BoardCardMoving(card.Id, Doing, card.Version), Token)).Value.Card;
        await rig.CatchUp();

        _ = (await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(card.Id, moved.Version, BoardBindingRules.EventEnter, "To Do", Doing) { SkillsOnly = true }, Token)).Value;

        Assert.Empty(rig.Starter.Started);
        _ = Assert.Single(rig.Columns.Sent);
    }

    // why: a route for 'done' hides the outcome column from a skill, but the workflow's own 'done' still goes there
    [Fact, Trait("Lane", "unit")]
    public async Task A_circle_through_the_workflows_outcome_column_is_refused_also_when_a_route_covers_the_skills_done()
    {
        var rig = await Rig.Start();
        _ = await SaveOk(rig, Enter("In Review", Doing));

        var saved = await rig.Bindings.Save(Combined() with { OutcomeRoutes = new Dictionary<string, string>(StringComparer.Ordinal) { ["done"] = "Done" } }, Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, saved.Error.Code);
    }

    private static SaveBoardBindingRequest Combined() =>
        new(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "In Review", Skills: [new BoardColumnSkill("review")]);

    private static async Task<BoardBindingRow> SaveOk(Rig rig, SaveBoardBindingRequest request)
    {
        var saved = await rig.Bindings.Save(request, Token);
        Assert.True(saved.IsSuccess, saved.IsError ? saved.Error.ToString() : null);
        await rig.CatchUp();
        return saved.Value.Binding;
    }

    private static async Task<(Rig Rig, BoardCardRow Card, WorkflowRunId Run)> CombinedRig(SaveBoardBindingRequest rule, bool autoMove = true)
    {
        var rig = await Rig.Start();
        _ = await SaveOk(rig, rule);
        Assert.True((await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: autoMove), Token)).IsSuccess);
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        await HumanMove(rig, card.Id, Doing);
        return (rig, card, Assert.Single(rig.Starter.Started).RunId);
    }

    private static async Task Ends(Rig rig, WorkflowRunId run, string kind)
    {
        await Said(rig, run, "ended", kind);
        await End(rig, run, WorkflowRunStatus.Succeeded);
        var settled = await rig.Outcomes.Settle(run, Token);
        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.ToString() : null);
        await rig.CatchUp();
    }

    // the move alone, without what the column then starts
    private static async Task<BoardCardRow> HumanMoveOnly(Rig rig, Core.Ids.BoardCardId card, string column)
    {
        var before = (await rig.Harness.Detail(card)).Card;
        using var human = rig.Harness.Boards.Human();
        var moved = (await rig.Cards.Move(new BoardCardMoving(card, column, before.Version), Token)).Value.Card;
        await rig.CatchUp();
        return moved;
    }
}
