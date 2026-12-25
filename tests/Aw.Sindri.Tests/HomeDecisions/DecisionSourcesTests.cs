using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>The two decision sources that are real on main (issue 5250): a workflow run's unanswered question, read from the needs-you view, and the aw-meta owner queue.</summary>
[Lane(TestLane.Unit)]
public sealed class DecisionSourcesTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(WorkflowSlug.From("nightly"), 2, 7);
    private static readonly NodeId _ask = NodeId.From("ask");
    private static readonly DateTimeOffset _now = HomeRowSamples.Since;

    private readonly ViewsHarness _v = new();
    private readonly InMemoryWorkflowRunStore _runs;

    public DecisionSourcesTests()
    {
        _runs = new InMemoryWorkflowRunStore(_v.Slice.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The rows Home holds once the sightings are raised.
    private static IReadOnlyList<HomeRow> Held(IReadOnlyList<HomeSighting> sightings) => HomePlanFold.Apply([], HomeDecisionReconcile.Plan(sightings, [], [], _now));

    private static MetaBoardRead Board(IReadOnlyList<MetaOwnerQuestion> open, IReadOnlyList<MetaOwnerQuestion> answered, string? team = "aw-dec17") =>
        new(team, MetaReadOutcome.Database, open, [], [], Problem: null) { AnsweredQuestions = answered };

    [Fact]
    public async Task An_unanswered_workflow_question_is_one_sighting_keyed_by_run_and_node()
    {
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(_run, _ask, "Ship the release?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow"));

        var read = await new WorkflowQuestionSource(_v.Views, _runs).Read([], _now, Token);

        Assert.True(read.Read.Ok);
        var seen = Assert.Single(read.Sightings);
        Assert.Equal(HomeDecisionIdentity.RunNode(_run.Value, _ask.Value), seen.Key);
        Assert.Equal(new HomeSurface(WorkflowQuestionSource.SourceName, $"question:{_run.Value}:{_ask.Value}"), seen.Surface);
        Assert.Equal((HomeKind.Question, "Ship the release?", HomeUrgency.Blocking), (seen.Row.Kind, seen.Row.Title, seen.Urgency));
        Assert.Equal("1", seen.Facts.Version);
        Assert.False(seen.Answered);
    }

    [Fact]
    public async Task A_held_question_the_view_no_longer_has_is_reported_answered_and_one_inside_a_loop_has_its_own_key()
    {
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(_run, _ask, "Ship a?", [], Default: null, TimeoutAt: null, "service:workflow"));
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(_run, _ask, "Ship b?", [], Default: null, TimeoutAt: null, "service:workflow") { Item = 2 });
        var source = new WorkflowQuestionSource(_v.Views, _runs);
        var held = Held((await source.Read([], _now, Token)).Sightings);
        await _v.Fold(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(_run, _ask, "yes", "human"));

        var read = await source.Read(held, _now, Token);

        Assert.Equal(HomeDecisionIdentity.RunNode(_run.Value, _ask.Value, 2), Assert.Single(read.Sightings, static s => !s.Answered).Key);
        Assert.Equal(HomeDecisionIdentity.RunNode(_run.Value, _ask.Value), Assert.Single(read.Sightings, static s => s.Answered).Key);
        var plan = HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now);
        Assert.Equal("need:" + HomeDecisionIdentity.RunNode(_run.Value, _ask.Value), Assert.Single(plan.Settled).Id.Value);
    }

    [Fact]
    public async Task A_question_of_a_run_that_works_for_an_item_has_the_items_repo_and_tracker_key()
    {
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(_run, _ask, "Ship the release?", [], Default: null, TimeoutAt: null, "service:workflow"));
        await _v.Fold(EventTypes.ItemCreated, new ItemCreated(_v.Slice.Ids.New<CommandId>(), A.FirstItemId, "The release", RepoName.From("demo"), Link: null, Body: null, Owner: null), A.FirstItemId);
        await _v.Fold(EventTypes.ItemLinked, new ItemLinked(_v.Slice.Ids.New<CommandId>(), A.FirstItemId, RecordKey.From("linear:issue/abc-123"), ItemAlias.From("ENG-142")), A.FirstItemId);
        var run = new WorkflowRun(_run, WorkflowId.From("WF-" + new string('1', 32)), 2, "{\"kind\":\"manual\"}", WorkflowRunStatus.Waiting, Outputs: null, Error: null, A.FirstItemId, _now, EndedAt: null);
        _ = (await _runs.Insert(run, Token)).Value;

        var seen = Assert.Single((await new WorkflowQuestionSource(_v.Views, _runs).Read([], _now, Token)).Sightings);

        Assert.Equal("demo", seen.Row.Repo?.Value);
        Assert.Equal("ENG-142", seen.CardHint?.IssueKey);
    }

    [Fact]
    public async Task An_open_meta_question_is_a_sighting_and_a_held_one_with_an_answer_says_so()
    {
        var open = new MetaOwnerQuestion(12, "aw-dec17-skills", "Merge #5250 before the UI PR?", _now, Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([open], [new MetaOwnerQuestion(11, "aw-dec17-ui", "Old one", _now, "yes", _now)]) };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());

        var read = await source.Read([], _now, Token);

        Assert.True(read.Read.Ok);
        var seen = Assert.Single(read.Sightings);
        Assert.Equal("meta:aw-dec17/q12", seen.Key);
        Assert.False(seen.Answered);
        Assert.Equal(("Merge #5250 before the UI PR?", "aw-dec17-skills"), (seen.Row.Title, seen.Row.Facts[2].Text));

        team.Board = Board([], [open with { Answer = "yes", AnsweredAt = _now }]);

        Assert.True(Assert.Single((await source.Read(Held(read.Sightings), _now, Token)).Sightings).Answered);
    }

    [Fact]
    public async Task The_answer_to_another_teams_question_with_the_same_number_answers_nothing()
    {
        var open = new MetaOwnerQuestion(3, "lane", "Ours?", _now, Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([open], []) };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);
        team.Board = Board([], [open with { Text = "Theirs?", Answer = "yes", AnsweredAt = _now }], "aw-dec18");   // asked at the same time: only the team tells the two apart

        var read = await source.Read(held, _now, Token);

        Assert.Empty(read.Sightings);
        Assert.True(HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now).IsEmpty);
    }

    [Fact]
    public async Task A_question_stays_open_while_a_team_without_that_number_is_read_and_its_own_teams_answer_closes_it()
    {
        var open = new MetaOwnerQuestion(3, "lane", "Ours?", _now, Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([open], []) };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);

        team.Board = Board([], [], "aw-dec18");
        var other = await source.Read(held, _now, Token);
        var whileOther = HomeDecisionReconcile.Plan(other.Sightings, [other.Read], held, _now);

        Assert.True(other.Read.Ok, other.Read.Reason);
        Assert.Empty(whileOther.Cleared);
        Assert.True(whileOther.IsEmpty);

        team.Board = Board([], [open with { Answer = "yes", AnsweredAt = _now }]);
        var own = await source.Read(held, _now, Token);

        Assert.Equal("need:meta:aw-dec17/q3", Assert.Single(HomeDecisionReconcile.Plan(own.Sightings, [own.Read], held, _now).Settled).Id.Value);
    }

    [Fact]
    public async Task Another_teams_question_with_the_same_number_is_a_second_row_and_leaves_the_first_as_it_is()
    {
        var ours = new MetaOwnerQuestion(3, "lane", "Ours?", _now, Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([ours], []) };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);

        team.Board = Board([ours with { Text = "Theirs?", AskedAt = _now.AddHours(1) }], [], "aw-dec18");
        var read = await source.Read(held, _now, Token);
        var plan = HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now);

        Assert.Empty(plan.Changed);
        Assert.Empty(plan.Cleared);
        var raised = Assert.Single(plan.Raised).Row;
        Assert.Equal(("need:meta:aw-dec18/q3", "Theirs?"), (raised.Id.Value, raised.Title));
        var rows = HomePlanFold.Apply(held, plan);
        Assert.Equal(2, rows.Count);
        Assert.Same(held[0], Assert.Single(rows, r => r.Id == held[0].Id));
    }

    [Fact]
    public async Task An_answer_in_a_team_that_is_no_longer_selected_settles_its_row_and_each_team_is_read_once()
    {
        var third = new MetaOwnerQuestion(3, "lane", "Ours?", _now, Answer: null, AnsweredAt: null);
        var fourth = third with { Number = 4, Text = "Ours too?" };
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([third, fourth], []) };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);
        team.Board = Board([], [], "aw-dec18");
        team.Boards["aw-dec17"] = Board([fourth], [third with { Answer = "yes", AnsweredAt = _now }]);
        var before = team.BoardReads;

        var read = await source.Read(held, _now, Token);
        var plan = HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now);

        Assert.Equal("need:meta:aw-dec17/q3", Assert.Single(plan.Settled).Id.Value);
        Assert.Empty(plan.Cleared);
        Assert.Empty(plan.Raised);
        Assert.Equal(HomeState.Open, Assert.Single(HomePlanFold.Apply(held, plan), static r => r.Id.Value == "need:meta:aw-dec17/q4").State);
        Assert.Equal(2, team.BoardReads - before);
    }

    [Fact]
    public async Task A_team_that_is_no_longer_selected_and_cannot_be_read_keeps_its_row_and_the_source_stays_ok()
    {
        var open = new MetaOwnerQuestion(3, "lane", "Ours?", _now, Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([open], []) };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);
        team.Board = Board([], [], "aw-dec18");
        team.Boards["aw-dec17"] = MetaBoardRead.Empty("aw-dec17", MetaReadOutcome.Unavailable, "aw-meta exited 2");

        var read = await source.Read(held, _now, Token);

        Assert.True(read.Read.Ok, read.Read.Reason);
        Assert.True(HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now).IsEmpty);
    }

    [Fact]
    public async Task A_question_Home_does_not_hold_is_not_raised_from_a_team_that_is_no_longer_selected()
    {
        var open = new MetaOwnerQuestion(3, "lane", "Ours?", _now, Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([open], []) };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);
        team.Board = Board([], [], "aw-dec18");
        team.Boards["aw-dec17"] = Board([open, open with { Number = 9, Text = "New there?" }], [open with { Number = 2, Answer = "yes", AnsweredAt = _now }]);

        var read = await source.Read(held, _now, Token);

        Assert.Empty(read.Sightings);
        Assert.True(HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now).IsEmpty);
    }

    [Fact]
    public async Task A_read_that_names_no_team_is_a_failed_read_and_keeps_the_questions()
    {
        var open = new MetaOwnerQuestion(3, "lane", "Ours?", _now, Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([open], []) };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);

        team.Board = Board([open], [], team: null);
        var read = await source.Read(held, _now, Token);

        Assert.Equal(new HomeSourceRead("aw-meta-owner", Ok: false, "aw-meta did not say which team it read"), read.Read);
        Assert.Empty(read.Sightings);
        Assert.True(HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now).IsEmpty);
    }

    [Theory]
    [InlineData(MetaReadOutcome.Unavailable, false)]
    [InlineData(MetaReadOutcome.Refused, false)]
    [InlineData(MetaReadOutcome.NotSetUp, true)]
    public async Task A_queue_that_was_not_read_keeps_its_reason_and_only_one_not_set_up_says_so(MetaReadOutcome outcome, bool notSetUp)
    {
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = MetaBoardRead.Empty(team: null, outcome, "no aw-meta") };

        var read = await new MetaOwnerQueueSource(team, new PassThroughScrubber()).Read([], _now, Token);

        Assert.Equal(new HomeSourceRead("aw-meta-owner", Ok: false, "no aw-meta") { NotSetUp = notSetUp }, read.Read);
        Assert.Empty(read.Sightings);
    }

    [Fact]
    public async Task Every_live_team_is_read_even_when_none_is_selected_and_same_number_is_two_rows()
    {
        var alphaQuestion = new MetaOwnerQuestion(12, "alpha-api", "Ship alpha?", _now, Answer: null, AnsweredAt: null);
        var betaQuestion = new MetaOwnerQuestion(12, "beta-ui", "Ship beta?", _now.AddMinutes(1), Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused"))
        {
            Board = MetaBoardRead.Empty(team: null, MetaReadOutcome.Unavailable, "several teams exist and none is selected"),
            LiveTeams = ["alpha", "beta"],
        };
        team.Boards["alpha"] = Board([alphaQuestion], [], "alpha");
        team.Boards["beta"] = Board([betaQuestion], [], "beta");

        var read = await new MetaOwnerQueueSource(team, new PassThroughScrubber()).Read([], _now, Token);
        var plan = HomeDecisionReconcile.Plan(read.Sightings, [read.Read], [], _now);

        Assert.True(read.Read.Ok, read.Read.Reason);
        Assert.NotNull(read.Read.KeyPrefixes);
        Assert.Equal(["meta:alpha/", "meta:beta/"], read.Read.KeyPrefixes, StringComparer.Ordinal);
        Assert.Equal(["need:meta:alpha/q12", "need:meta:beta/q12"], [.. plan.Raised.Select(static r => r.Row.Id.Value)], StringComparer.Ordinal);
    }

    [Fact]
    public async Task When_one_of_several_live_teams_cannot_be_read_the_others_reach_Home_and_its_held_rows_stay()
    {
        var alphaQuestion = new MetaOwnerQuestion(1, "alpha-api", "Ship alpha?", _now, Answer: null, AnsweredAt: null);
        var betaQuestion = new MetaOwnerQuestion(5, "beta-ui", "Ship beta?", _now, Answer: null, AnsweredAt: null);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([betaQuestion], [], "beta") };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);
        team.LiveTeams = ["alpha", "beta"];
        team.Boards["alpha"] = Board([alphaQuestion], [], "alpha");
        team.Boards["beta"] = MetaBoardRead.Empty("beta", MetaReadOutcome.Unavailable, "aw-meta exited 2");

        var read = await source.Read(held, _now, Token);
        var plan = HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now);

        Assert.True(read.Read.Ok, read.Read.Reason);
        Assert.Equal("need:meta:alpha/q1", Assert.Single(plan.Raised).Row.Id.Value);
        Assert.Empty(plan.Cleared);
    }

    [Fact]
    public async Task When_every_live_team_fails_the_source_is_failed_and_held_rows_stay()
    {
        var held = HeldLegacy(new MetaOwnerQuestion(3, "alpha-api", "Q?", _now, Answer: null, AnsweredAt: null));
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { LiveTeams = ["alpha", "beta"] };
        team.Boards["alpha"] = MetaBoardRead.Empty("alpha", MetaReadOutcome.Unavailable, "alpha db damaged");
        team.Boards["beta"] = MetaBoardRead.Empty("beta", MetaReadOutcome.Unavailable, "beta db damaged");

        var read = await new MetaOwnerQueueSource(team, new PassThroughScrubber()).Read(held, _now, Token);

        Assert.False(read.Read.Ok);
        Assert.Empty(read.Sightings);
        Assert.True(HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now).IsEmpty);
    }

    [Fact]
    public async Task When_no_team_is_live_held_questions_stay_and_answers_still_settle()
    {
        var third = new MetaOwnerQuestion(3, "alpha-api", "First?", _now, Answer: null, AnsweredAt: null);
        var fourth = third with { Number = 4, Text = "Second?" };
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { Board = Board([third, fourth], [], "alpha") };
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());
        var held = Held((await source.Read([], _now, Token)).Sightings);
        team.LiveTeams = [];
        team.Boards["alpha"] = Board([fourth], [third with { Answer = "yes", AnsweredAt = _now }], "alpha");

        var read = await source.Read(held, _now, Token);
        var plan = HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now);

        Assert.True(read.Read.Ok, read.Read.Reason);
        Assert.Equal("need:meta:alpha/q3", Assert.Single(plan.Settled).Id.Value);
        Assert.Empty(plan.Cleared);
        Assert.Equal(HomeState.Open, Assert.Single(HomePlanFold.Apply(held, plan), static r => string.Equals(r.Id.Value, "need:meta:alpha/q4", StringComparison.Ordinal)).State);
    }

    [Fact]
    public async Task A_legacy_default_row_clears_when_replaced_by_a_live_teams_key_and_settles_when_answered()
    {
        var question = new MetaOwnerQuestion(12, "alpha-api", "Ship alpha?", _now, Answer: null, AnsweredAt: null);
        var held = HeldLegacy(question);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { LiveTeams = ["alpha"] };
        team.Boards["alpha"] = Board([question], [], "alpha");
        var source = new MetaOwnerQueueSource(team, new PassThroughScrubber());

        var replaced = await source.Read(held, _now, Token);
        var replacePlan = HomeDecisionReconcile.Plan(replaced.Sightings, [replaced.Read], held, _now);

        Assert.Equal("need:meta:alpha/q12", Assert.Single(replacePlan.Raised).Row.Id.Value);
        Assert.Equal("need:meta:default/q12", Assert.Single(replacePlan.Cleared).Value);

        team.Boards["alpha"] = Board([], [question with { Answer = "yes", AnsweredAt = _now }], "alpha");
        var answered = await source.Read(held, _now, Token);
        var answerPlan = HomeDecisionReconcile.Plan(answered.Sightings, [answered.Read], held, _now);

        Assert.Equal("need:meta:default/q12", Assert.Single(answerPlan.Settled).Id.Value);
        Assert.Empty(answerPlan.Cleared);
    }

    [Fact]
    public async Task A_legacy_default_row_stays_while_a_live_team_cannot_be_read()
    {
        var question = new MetaOwnerQuestion(12, "beta-ui", "Ship beta?", _now, Answer: null, AnsweredAt: null);
        var held = HeldLegacy(question);
        var team = new FakeMetaTeamReader(MetaTeamRead.NotAvailable("unused")) { LiveTeams = ["alpha", "beta"] };
        team.Boards["alpha"] = Board([], [], "alpha");
        team.Boards["beta"] = MetaBoardRead.Empty("beta", MetaReadOutcome.Unavailable, "aw-meta exited 2");

        var read = await new MetaOwnerQueueSource(team, new PassThroughScrubber()).Read(held, _now, Token);
        var plan = HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now);

        Assert.True(read.Read.Ok, read.Read.Reason);
        Assert.Empty(plan.Cleared);
    }

    private static IReadOnlyList<HomeRow> HeldLegacy(MetaOwnerQuestion question)
    {
        var key = HomeDecisionIdentity.MetaQuestion("default", question.Number);
        var number = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"q{question.Number}");
        var row = new HomeRow(
            HomeRowId.From("meta:question:" + number),
            Version: 1,
            HomeKind.Question,
            HomeGroup.NeedsYou,
            question.Text,
            [new HomeFact(HomeFactKind.Why, "asking"), new HomeFact(HomeFactKind.Ref, number), new HomeFact(HomeFactKind.From, question.AskedBy)],
            WaitsOn: "you",
            question.AskedAt,
            new HomeRank(Blocks: 0, MetaOwnerQueueSource.Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            Links: [],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["answer", "open-session"],
            new HomeSource(MetaOwnerQueueSource.SourceName, _now, Connection: null));
        var version = question.AskedAt.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Held([new HomeSighting(key, new HomeSurface(MetaOwnerQueueSource.SourceName, number), row, new HomeDecisionFacts(Version: version), HomeUrgency.Blocking, "Answer the lane's question")]);
    }
}
