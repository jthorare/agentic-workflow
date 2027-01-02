using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the word of a card's agent does: the column's next skill, the next column, or a card that asks the person.</summary>
public sealed partial class BoardColumnBindingTests
{
    private const string Review = "In Review";

    [Fact, Trait("Lane", "unit")]
    public async Task Done_sends_the_columns_next_skill_and_the_card_shows_it()
    {
        var (rig, card) = await Sent(_two);

        await Says(rig, card, ColumnReport.Done);

        Assert.Equal(["rootCause", "review"], rig.Columns.Sent.Select(static s => s.Skill), StringComparer.Ordinal);
        Assert.EndsWith(":1:2", rig.Columns.Sent[1].EventKey, StringComparison.Ordinal);
        var shown = (await rig.Harness.Detail(card)).Card;
        Assert.Equal((Doing, "2 of 2: review"), (shown.Column, shown.AutoMove?.Text));
        await rig.Restart();
        Assert.Equal(2, (await rig.Harness.Detail(card)).Card.ColumnRun?.Position);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(ColumnReport.Findings, "Drafts")]
    [InlineData(ColumnReport.Clean, Review)]
    [InlineData(ColumnReport.Ready, "Done")]
    [InlineData(ColumnReport.Merged, "Done")]
    [InlineData(ColumnReport.Done, Review)]   // the default column
    public async Task An_outcome_moves_the_card_to_the_column_the_rule_names(ColumnReport report, string column)
    {
        var (rig, card) = await Routed(Review, ("Findings", "drafts"), ("clean", Review), ("ready", "Done"), ("merged", "Done"));

        await Says(rig, card, report);

        var detail = await rig.Harness.Detail(card);
        Assert.Equal((column, null), (detail.Card.Column, detail.Card.AutoMove));
        Assert.Equal("service:columns", detail.History.Where(static l => l.Change == BoardCardChange.Moved).MaxBy(static l => l.Sequence)?.Actor);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_next_column_sends_its_skill_and_starts_no_workflow_also_with_auto_move_off()
    {
        var (rig, card) = await Routed(done: null, ("clean", Review));
        await SaveRoutes(rig, Review, "shipRelease", routes: null, done: null);
        _ = (await rig.Bindings.Save(Enter(Review, destination: null), Token)).Value;
        _ = (await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: false), Token)).Value;
        await rig.CatchUp();

        await Says(rig, card, ColumnReport.Clean);

        Assert.Equal(["review", "shipRelease"], rig.Columns.Sent.Select(static s => s.Skill), StringComparer.Ordinal);
        Assert.Empty(rig.Starter.Started);
        Assert.Equal("1 of 1: shipRelease", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(ColumnReport.Blocked, "review ended with blocked. The agent can't go on. The agent says: Which one?")]
    [InlineData(ColumnReport.NeedsAnswer, "review ended with needs-answer. The agent waits for your answer. The agent says: Which one?")]
    [InlineData(ColumnReport.Findings, "review ended with findings. This column names no next column for that. Move the card by hand. The agent says: Which one?")]
    [InlineData(ColumnReport.Done, "review ended with done. This column names no next column for that. Move the card by hand. The agent says: Which one?")]
    public async Task An_outcome_without_a_column_leaves_the_card_and_says_why(ColumnReport report, string text)
    {
        var (rig, card) = await Routed(done: null, ("clean", Review));

        await Says(rig, card, report, "Which\n  one?");

        var shown = (await rig.Harness.Detail(card)).Card;
        Assert.Equal((Doing, BoardAutoMoveReasons.OutcomeStays, text), (shown.Column, shown.AutoMove?.Reason, shown.AutoMove?.Text));
        _ = Assert.Single(rig.Columns.Sent);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_answered_question_goes_on_to_the_next_column()
    {
        var (rig, card) = await Routed(done: null, ("clean", Review));

        await Says(rig, card, ColumnReport.NeedsAnswer);
        await Says(rig, card, ColumnReport.Clean);

        Assert.Equal(Review, (await rig.Harness.Detail(card)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_would_enter_a_column_again_on_its_own_stays_and_says_so()
    {
        var (rig, card) = await Routed(done: null, ("clean", Review));
        await Move(rig, card, Review, rig.Harness.Boards.Session);
        await Move(rig, card, Doing, rig.Harness.Boards.Session);

        await Says(rig, card, ColumnReport.Clean);

        var shown = (await rig.Harness.Detail(card)).Card;
        Assert.Equal((Doing, BoardAutoMoveReasons.ChainStopped), (shown.Column, shown.AutoMove?.Reason));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_skill_columns_with_a_limit_of_three_go_round_three_times_and_then_stop()
    {
        var rig = await Rig.Start();
        Saved(await rig.Bindings.Save(RouteRule(Review, "review", new Dictionary<string, string>(StringComparer.Ordinal) { ["findings"] = Addressing, ["clean"] = "Done" }, done: null) with { MaxAutoEntries = 3 }, Token));
        Saved(await rig.Bindings.Save(RouteRule(Addressing, "addressReview", routes: null, done: Review) with { MaxAutoEntries = 3 }, Token));
        await rig.CatchUp();
        var card = (await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12")).Id;
        await HumanMove(rig, card, Review);

        for (var round = 0; round < 3; round++)
        {
            await Says(rig, card, ColumnReport.Findings);
            await Says(rig, card, ColumnReport.Done);
        }

        await Says(rig, card, ColumnReport.Findings);

        var shown = (await rig.Harness.Detail(card)).Card;
        Assert.Equal((Review, BoardAutoMoveReasons.ChainStopped), (shown.Column, shown.AutoMove?.Reason));
        Assert.Contains("3 times", shown.AutoMove?.Text, StringComparison.Ordinal);
        Assert.Equal(7, rig.Columns.Sent.Count);
        _ = Assert.Single(await NeedsYou(rig));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hands_off_card_stays_and_a_paused_rule_moves_nothing()
    {
        var (rig, card) = await Routed(done: null, ("clean", Review));
        var rule = Assert.Single((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value);
        _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(BoardCardsHarness.Bugs.Value, rule.Id.Value, Paused: true, Disabled: false), Token)).Value;
        await rig.CatchUp();
        await Says(rig, card, ColumnReport.Clean);
        Assert.Contains("rule is off", (await rig.Harness.Detail(card)).Card.AutoMove?.Text, StringComparison.Ordinal);

        _ = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;
        await rig.CatchUp();
        await Says(rig, card, ColumnReport.Findings);

        var shown = (await rig.Harness.Detail(card)).Card;
        Assert.Equal(Doing, shown.Column);
        Assert.Contains("hands-off", shown.AutoMove?.Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_archived_board_moves_nothing_and_sends_no_next_skill()
    {
        var (routedRig, routedCard) = await Routed(done: null, ("clean", Review));
        await Record(routedRig, EventTypes.BoardArchived, new BoardArchived(BoardCardsHarness.Bugs));
        await Says(routedRig, routedCard, ColumnReport.Clean);
        Assert.Equal((Doing, BoardAutoMoveReasons.ColumnSkill), ((await routedRig.Harness.Detail(routedCard)).Card.Column, (await routedRig.Harness.Detail(routedCard)).Card.AutoMove?.Reason));

        var (multiRig, multiCard) = await Sent(_two);
        await Record(multiRig, EventTypes.BoardArchived, new BoardArchived(BoardCardsHarness.Bugs));
        await Says(multiRig, multiCard, ColumnReport.Done);
        _ = Assert.Single(multiRig.Columns.Sent);
    }

    // why: Sindri may stop between the record and the move; the agent's call failed then, and it calls again
    [Fact, Trait("Lane", "unit")]
    public async Task A_word_that_was_recorded_and_not_followed_can_be_said_again()
    {
        var (rig, card) = await Routed(done: null, ("clean", Review));
        var run = (await rig.Harness.Detail(card)).Card.ColumnRun!;
        await rig.Harness.Record(EventTypes.BoardColumnReported, new BoardColumnReported(card, run.Entry, 1, ColumnReport.Clean), "reported:1");
        await rig.CatchUp();

        await Says(rig, card, ColumnReport.Clean);

        Assert.Equal(Review, (await rig.Harness.Detail(card)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_agent_is_told_the_outcomes_the_rule_names()
    {
        var (rig, card) = await Routed(done: null, ("findings", "Drafts"), ("clean", Review));
        Assert.Equal(["findings", "clean", "blocked", "needs-answer"], Assert.Single(rig.Columns.Sent).Outcomes, StringComparer.Ordinal);

        var (two, _) = await Sent(_two);
        Assert.Equal(["done", "blocked", "needs-answer"], Assert.Single(two.Columns.Sent).Outcomes, StringComparer.Ordinal);
        Assert.Equal(Doing, (await rig.Harness.Detail(card)).Card.Column);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("clean", "Nowhere", "SND-IN-001")]
    [InlineData("perfect", Review, "SND-IN-001")]
    [InlineData("blocked", Review, "SND-IN-001")]
    [InlineData("clean", "in progress", "SND-BOARD-008")]
    public async Task A_route_that_cannot_work_is_not_saved(string word, string column, string code)
    {
        var rig = await Rig.Start();

        var saved = await rig.Bindings.Save(RouteRule(Doing, "review", new Dictionary<string, string>(StringComparer.Ordinal) { [word] = column }, done: null), Token);

        Assert.Equal(code.StartsWith("SND-IN", StringComparison.Ordinal) ? SindriErrors.InvalidInput.Code : code, saved.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_workflows_rule_takes_no_routes()
    {
        var rig = await Rig.Start();

        var saved = await rig.Bindings.Save(Enter(Doing, destination: null) with { OutcomeRoutes = new Dictionary<string, string>(StringComparer.Ordinal) { ["clean"] = Review } }, Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, saved.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_columns_that_send_a_card_to_each_other_are_refused()
    {
        var (rig, _) = await Routed(done: null, ("findings", "Drafts"), ("clean", Review));

        var saved = await rig.Bindings.Save(RouteRule(Review, "addressReview", routes: null, done: Doing), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, saved.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_save_without_routes_keeps_them_and_an_empty_map_takes_them_away()
    {
        var (rig, _) = await Routed(done: null, ("CLEAN", "in review"));

        await rig.SaveSkills(new BoardColumnSkill("review"));
        await rig.Restart();
        Assert.Equal([KeyValuePair.Create("clean", Review)], (await Rule(rig)).OutcomeRoutes);

        await SaveRoutes(rig, Doing, "review", new Dictionary<string, string>(StringComparer.Ordinal), done: null);
        Assert.Null((await Rule(rig)).OutcomeRoutes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Guidance_keeps_routes_and_dropping_skills_clears_them_everywhere()
    {
        var (rig, card) = await Routed(done: "Drafts", ("clean", Review));

        _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null) { Guidance = "Keep it small." }, Token)).Value;
        await rig.CatchUp();
        var kept = await Rule(rig);
        Assert.Equal(("Drafts", "Keep it small."), (kept.OutcomeDestination, kept.Guidance));
        Assert.Equal([KeyValuePair.Create("clean", Review)], kept.OutcomeRoutes);

        var refused = await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null, OutcomeDestination: Review, Skills: []) { Guidance = "Keep it small." }, Token);
        Assert.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);

        _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null, Skills: []) { Guidance = "Keep it small." }, Token)).Value;
        await rig.CatchUp();
        var cleared = await Rule(rig);
        Assert.Equal((null, null, 0), (cleared.OutcomeDestination, cleared.OutcomeRoutes, cleared.Skills?.Count));
        Assert.True((await rig.Bindings.Save(RouteRule(Review, "addressReview", routes: null, done: Doing), Token)).IsSuccess);

        await Says(rig, card, ColumnReport.Clean);
        Assert.Equal(Doing, (await rig.Harness.Detail(card)).Card.Column);
        Assert.Contains("rule is off", (await rig.Harness.Detail(card)).Card.AutoMove?.Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task On_a_two_skill_column_a_routed_outcome_moves_immediately_while_done_sends_the_next_skill()
    {
        var rig = await Rig.Start();
        var routes = new Dictionary<string, string>(StringComparer.Ordinal) { ["findings"] = "Drafts" };
        _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null, OutcomeDestination: Review, Skills: _two, OutcomeRoutes: routes), Token)).Value;
        await rig.CatchUp();
        var card = (await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12")).Id;
        await HumanMove(rig, card, Doing);

        Assert.Equal(["done", "findings", "blocked", "needs-answer"], Assert.Single(rig.Columns.Sent).Outcomes, StringComparer.Ordinal);
        await Says(rig, card, ColumnReport.Findings);

        Assert.Equal("Drafts", (await rig.Harness.Detail(card)).Card.Column);
        _ = Assert.Single(rig.Columns.Sent);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Preview_unpausing_and_sentences_see_outcome_routes_and_ignore_overridden_done_destination()
    {
        var (rig, _) = await Routed(done: null, ("clean", Review));
        await SaveRoutes(rig, Review, "addressReview", routes: null, done: null);
        var reviewRule = (await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value.Single(static r => string.Equals(r.Column, Review, StringComparison.Ordinal));
        _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(BoardCardsHarness.Bugs.Value, reviewRule.Id.Value, Paused: true, Disabled: false), Token)).Value;
        await rig.CatchUp();
        await SaveRoutes(rig, Review, "addressReview", routes: null, done: Doing);

        var unpaused = await rig.Bindings.SetState(new SetBoardBindingStateRequest(BoardCardsHarness.Bugs.Value, reviewRule.Id.Value, Paused: false, Disabled: false), Token);
        Assert.Equal(SindriErrors.BoardBindingLoop.Code, unpaused.Error.Code);

        var sample = new BoardCardRow(BoardCardId.From("crd-sample"), BoardCardsHarness.Bugs, "To Do", "Sample", "ENG-1", PrimaryPr: null, HandsOff: false, Version: 1, rig.Clock.GetUtcNow());
        var preview = await rig.Bindings.Preview(new PreviewBoardBindingRequest(RouteRule(Review, "addressReview", routes: null, done: Doing), sample, "To Do", Review), Token);
        Assert.Equal(SindriErrors.BoardBindingLoop.Code, preview.Value.Code);

        var active = (await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value.Select(static r => r with { Paused = false }).ToList();
        Assert.Contains("review", Assert.Single(BoardBindingCircles.Sentences(active)), StringComparison.Ordinal);

        // overriding 'done' in outcomeRoutes makes OutcomeDestination unreachable so it does not cause a false loop
        Assert.Equal(["Drafts"], ColumnOutcomes.Destinations(Doing, new Dictionary<string, string>(StringComparer.Ordinal) { ["done"] = "Drafts" }, runsWorkflow: false), StringComparer.Ordinal);
    }

    private static async Task<BoardBindingRow> Rule(Rig rig) => Assert.Single((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value);

    private static SaveBoardBindingRequest RouteRule(string column, string skill, Dictionary<string, string>? routes, string? done) =>
        new(BoardCardsHarness.Bugs.Value, column, BoardBindingRules.EventEnter, Workflow: null, OutcomeDestination: done, Skills: [new BoardColumnSkill(skill)], OutcomeRoutes: routes);

    private static async Task SaveRoutes(Rig rig, string column, string skill, Dictionary<string, string>? routes, string? done)
    {
        _ = (await rig.Bindings.Save(RouteRule(column, skill, routes, done), Token)).Value;
        await rig.CatchUp();
    }

    // a card that a person put into a column with the skill 'review' and these routes
    private static async Task<(Rig Rig, BoardCardId Card)> Routed(string? done, params (string Word, string Column)[] routes)
    {
        var rig = await Rig.Start();
        await SaveRoutes(rig, Doing, "review", routes.ToDictionary(static r => r.Word, static r => r.Column, StringComparer.Ordinal), done);
        var card = (await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12")).Id;
        await HumanMove(rig, card, Doing);
        return (rig, card);
    }

    // the agent that got the card's newest line ends that skill
    private static async Task Says(Rig rig, BoardCardId card, ColumnReport report, string? note = null)
    {
        var line = rig.Columns.Sent[^1];
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, ColumnSkills.Request(card, line.EventKey), _agent));
        var said = await Reports(rig, wakes, _agent)(new FinishColumnSkillRequest(line.Skill, report, note));
        Assert.True(said.IsSuccess, said.IsError ? said.Error.Message : null);
        await rig.CatchUp();
    }
}
