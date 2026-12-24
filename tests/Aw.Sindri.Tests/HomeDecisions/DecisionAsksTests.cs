using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>What a decision row asks, read by id (issue 5251): whole, with its proof, the raw log as a link, the exact target, and what each action would do before anything is sent.</summary>
[Lane(TestLane.Unit)]
public sealed class DecisionAsksTests
{
    private readonly DecisionHarness _h = new();

    internal static HomeRowId MetaRow { get; } = HomeRowId.From("need:meta:default/q7");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static HomeSighting MetaQuestion() =>
        new("meta:default/q7", new HomeSurface("aw-meta-owner", "q7"), HomeRowSamples.Row("meta:question:q7") with { Title = "Which port?" }, new HomeDecisionFacts(Version: "1790000000"), HomeUrgency.Blocking, "Answer the lane's question");

    [Fact]
    public async Task A_question_is_served_with_everything_a_person_needs_to_settle_it()
    {
        await _h.Ask();

        var ask = await Read();

        Assert.Equal(("Ship the release?", "Two of 412 tests fail on main.", "no", "The release waits a day."), (ask.Decision, ask.Observed, ask.Recommended, ask.Tradeoff));
        Assert.Equal(["yes", "no"], ask.Options);
        Assert.Equal(["https://ci.example/run/7"], ask.Proof);
        Assert.Equal(("workflow-run/ship@1:4", "no", false), (ask.Log, ask.Default, ask.TakesText));
        Assert.Null(ask.CannotAnswer);
    }

    [Fact]
    public async Task The_target_names_the_run_node_branch_and_card_and_the_versions_to_send_back()
    {
        await _h.Ask();

        var ask = await Read();

        Assert.Equal(("ship@1:4", "ship", "ask", "feat/ship", "crd-1", "Ship it"), (ask.Target.Run?.Value, ask.Target.Workflow?.Value, ask.Target.Node?.Value, ask.Target.Branch, ask.Target.Card?.Value, ask.Target.CardTitle));
        Assert.Equal("crd-1@v1", ask.Expect.Card);
        Assert.Equal(16, ask.Expect.Evidence.Length);
    }

    [Fact]
    public async Task Every_action_says_what_it_would_do_before_it_is_sent()
    {
        await _h.Ask();

        var effects = (await Read()).Effects;

        Assert.Equal(["accept:no", "choose:yes", "choose:no", "clarify:", "defer:"], effects.Select(static e => $"{e.Action}:{e.Option}"), StringComparer.Ordinal);
        Assert.Equal("Answers \"no\" to 'ask' of run ship@1:4 (branch feat/ship, card crd-1). The run goes on with it.", effects[0].Effect);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task A_field_the_question_does_not_have_is_null_or_empty()
    {
        await _h.Ask(DecisionHarness.Question(free: true) with { Observed = null, Proof = null });

        var ask = await Read();

        Assert.Null(ask.Observed);
        Assert.Null(ask.Recommended);
        Assert.Null(ask.Tradeoff);
        Assert.Null(ask.Default);
        Assert.Empty(ask.Options);
        Assert.Empty(ask.Proof);
        Assert.True(ask.TakesText);
        Assert.Equal(["choose", "clarify", "defer"], ask.Effects.Select(static e => e.Action), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_effect_of_a_defer_says_when_the_question_is_answered_without_the_owner()
    {
        await _h.Ask(DecisionHarness.Question(until: _h.Slice.Clock.GetUtcNow().AddHours(2)));

        var defer = (await Read()).Effects[^1];

        Assert.Equal("defer", defer.Action);
        Assert.Contains("then answers \"no\"", defer.Effect, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answered_question_offers_no_action_and_keeps_its_words()
    {
        await _h.Ask();
        await _h.Append(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(DecisionHarness.Run, DecisionHarness.Question().Node, "yes", "session:mcp"), "workflow.answered:ship@1:4:ask");

        var ask = await Read();

        Assert.Equal("Ship the release?", ask.Decision);
        Assert.Contains("already answered", ask.CannotAnswer, StringComparison.Ordinal);
        Assert.Empty(ask.Effects);
    }

    [Fact]
    public async Task A_question_past_its_deadline_offers_no_action()
    {
        await _h.Ask(DecisionHarness.Question(until: _h.Slice.Clock.GetUtcNow().AddHours(2)));
        _h.Slice.Clock.Advance(TimeSpan.FromHours(2));

        var ask = await Read();

        Assert.Contains("stopped waiting", ask.CannotAnswer, StringComparison.Ordinal);
        Assert.Empty(ask.Effects);
    }

    [Fact]
    public async Task An_aw_meta_question_is_shown_and_says_where_to_answer_it()
    {
        await _h.Raise(MetaQuestion());

        var ask = (await _h.Asks().Read(await _h.Held(MetaRow), Token)).Value!;   // why: the row is a decision

        Assert.Equal("Which port?", ask.Decision);
        Assert.Null(ask.Log);
        Assert.Null(ask.CannotAnswer);
        Assert.True(ask.TakesText);
        Assert.Contains("aw-meta relays it to the lane", ask.Effects.Single(static e => e.Option is null && string.Equals(e.Action, "choose", StringComparison.Ordinal)).Effect, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_muted_decision_does_not_advertise_defer()
    {
        await _h.Ask();
        await _h.Append(EventTypes.HomeRowMuted, new HomeRowMuted(DecisionHarness.Row, 2), "home.row.muted:test");

        var ask = await Read();

        Assert.DoesNotContain(ask.Effects, static e => e.Action == "defer");
        Assert.Contains(ask.Effects, static e => e.Action == "accept");
    }

    [Fact]
    public async Task A_row_that_is_no_decision_asks_nothing() =>
        Assert.Null((await _h.Asks().Read(HomeRowSamples.Row(), Token)).Value);

    private async Task<HomeAsk> Read() => (await _h.Asks().Read(await _h.Held(), Token)).Value!;   // why: the row is a decision
}
