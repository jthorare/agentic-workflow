using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>The owner settles a decision from Home (issue 5251): four actions, each refused with its own reason when what the person read moved, and the answer shown on Home and on the card.</summary>
[Lane(TestLane.Unit)]
public sealed class ActOnDecisionTests
{
    private readonly DecisionHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accepting_sends_the_recommended_answer_once_and_says_what_it_did()
    {
        await _h.Ask();

        var done = await Act("accept");

        var sent = Assert.Single(_h.Answerer.Answers);
        Assert.Equal(("no", DecisionHarness.Run), (sent.Choice, sent.Run));
        Assert.Null(sent.Text);
        Assert.StartsWith("human:", sent.By, StringComparison.Ordinal);
        Assert.Equal(("accept", "no", "crd-1"), (done.Value.Action, done.Value.Answer, done.Value.Target.Card?.Value));
        Assert.Equal("Answers \"no\" to 'ask' of run ship@1:4 (branch feat/ship, card crd-1). The run goes on with it.", done.Value.Effect);
    }

    [Fact]
    public async Task An_answer_takes_the_decision_off_Home_and_off_its_card()
    {
        await _h.Ask();
        Assert.Equal(DecisionHarness.Row, Assert.Single(await OnCard() ?? []));

        _ = (await Act("choose", choice: "yes")).Value;
        await _h.Project();

        var row = await _h.Held();
        Assert.Equal((HomeState.Done, "workflow-questions"), (row.State, row.Decision!.AnsweredOn));
        Assert.Null(await OnCard());
        Assert.Equal("yes", Assert.Single(_h.Answerer.Answers).Choice);
    }

    [Fact]
    public async Task A_question_without_options_takes_the_persons_own_text()
    {
        await _h.Ask(DecisionHarness.Question(free: true));

        var done = await Act("choose", text: "On Friday");

        Assert.Equal("On Friday", Assert.Single(_h.Answerer.Answers).Text);
        Assert.Contains("your text", done.Value.Effect, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_free_text_choose_over_4000_chars_or_with_a_choice_is_refused_with_the_home_code()
    {
        await _h.Ask(DecisionHarness.Question(free: true));

        var tooLong = await Act("choose", text: new string('a', 4001));
        var wrongChoice = await Act("choose", choice: "yes");

        Assert.Equal(("SND-HOME-013", "SND-HOME-004"), (tooLong.Error.Code, wrongChoice.Error.Code));
        AssertNothingHappened();
    }

    [Fact]
    public async Task A_clarification_over_8000_chars_is_refused_with_SND_HOME_013()
    {
        await _h.Ask();

        var tooLong = await Act("clarify", text: new string('x', 8001));

        Assert.Equal("SND-HOME-013", tooLong.Error.Code);
        AssertNothingHappened();
    }

    [Fact]
    public async Task A_non_decision_row_refuses_every_act()
    {
        await _h.Ask();
        var plain = HomeRowSamples.Row("gh:pr:jthorare/agentic-workflow#99") with { Decision = null };
        await _h.Append(EventTypes.HomeRowRaised, new HomeRowRaised(plain, []), "plain-row");

        var refused = await Send(new ActOnDecisionRequest(plain.Id, "accept", new DecisionExpect("1", "x")));

        Assert.Equal("SND-HOME-004", refused.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task A_muted_decision_refuses_defer_and_stays_muted_when_answered()
    {
        await _h.Ask();
        await _h.Append(EventTypes.HomeRowMuted, new HomeRowMuted(DecisionHarness.Row, 2), "home.row.muted:test");

        var deferred = await Act("defer", until: _h.Slice.Clock.GetUtcNow().AddHours(1));
        Assert.Equal("SND-HOME-004", deferred.Error.Code);

        var answered = await Act("accept");
        await _h.Project();

        Assert.True(answered.IsSuccess);
        Assert.Equal(HomeState.Muted, (await _h.Held()).State);
        Assert.DoesNotContain(EventTypes.HomeRowCleared, _h.Types(), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("choose", "maybe", null, "SND-HOME-004")]
    [InlineData("choose", null, "my own", "SND-HOME-004")]
    [InlineData("choose", null, null, "SND-HOME-004")]
    [InlineData("merge", null, null, "SND-HOME-004")]
    [InlineData("clarify", null, "  ", "SND-HOME-013")]
    [InlineData("defer", null, null, "SND-HOME-008")]
    public async Task An_act_that_does_not_fit_the_question_is_refused_and_sends_nothing(string action, string? choice, string? text, string code)
    {
        await _h.Ask();

        var refused = await Act(action, choice, text);

        Assert.Equal(code, refused.Error.Code);
        AssertNothingHappened();
    }

    [Theory]
    [InlineData("choose", "yes", "only after lunch", null, "'text'", "'clarify'")]
    [InlineData("accept", "yes", null, null, "'choice'", "'choose'")]
    [InlineData("accept", null, "only after lunch", null, "'text'", "'clarify'")]
    [InlineData("defer", null, "only after lunch", 2, "'text'", "'clarify'")]
    [InlineData("clarify", "yes", "Which two tests?", null, "'choice'", "'choose'")]
    [InlineData("accept", null, null, 2, "'until'", "'defer'")]
    public async Task A_field_the_action_does_not_use_is_refused_by_name_and_never_dropped(string action, string? choice, string? text, int? hours, string field, string instead)
    {
        await _h.Ask();

        var refused = await Act(action, choice, text, hours is { } h ? _h.Slice.Clock.GetUtcNow().AddHours(h) : null);

        Assert.True(refused.IsError);
        Assert.Equal("SND-HOME-004", refused.Error.Code);
        Assert.Contains(field, refused.Error.Message, StringComparison.Ordinal);
        Assert.Contains(instead, refused.Error.Message, StringComparison.Ordinal);
        AssertNothingHappened();
    }

    [Fact]
    public async Task Accepting_without_a_recommendation_is_refused()
    {
        await _h.Ask(DecisionHarness.Question() with { Recommended = null });

        var refused = await Act("accept");

        Assert.Equal("SND-HOME-004", refused.Error.Code);
        AssertNothingHappened();
    }

    [Fact]
    public async Task An_act_without_the_versions_the_person_saw_is_refused()
    {
        await _h.Ask();

        var none = await Send(new ActOnDecisionRequest(DecisionHarness.Row, "accept", Expect: null));
        var half = await Send(new ActOnDecisionRequest(DecisionHarness.Row, "accept", new DecisionExpect(Ask: "4")));

        Assert.Equal(("SND-HOME-011", "SND-HOME-011"), (none.Error.Code, half.Error.Code));
        AssertNothingHappened();
    }

    [Fact]
    public async Task An_answered_question_is_refused_as_closed()
    {
        await _h.Ask();
        var seen = await _h.Seen();
        await _h.Append(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(DecisionHarness.Run, DecisionHarness.Question().Node, "yes", "session:mcp"), "workflow.answered:ship@1:4:ask");

        var refused = await Act("accept", expect: seen);

        Assert.Equal("SND-HOME-017", refused.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task A_question_asked_again_since_is_refused_as_superseded()
    {
        await _h.Ask();
        var seen = await _h.Seen();
        await _h.Append(EventTypes.WorkflowQuestion, DecisionHarness.Question() with { Question = "Ship it on Friday?" }, "workflow.question:ship@1:4:ask:again");

        var refused = await Act("accept", expect: seen);

        Assert.Equal("SND-HOME-018", refused.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task Evidence_or_a_head_that_moved_is_refused()
    {
        await _h.Ask();
        var seen = await _h.Seen();
        var row = await _h.Held();
        var decision = row.Decision! with { Facts = row.Decision.Facts with { Head = "def456" } };
        var moved = new HomeRowChanged(row.Id, row.Version + 1, row.Title, row.Facts, row.WaitsOn, Rank: null, BlocksList: null, row.Links, row.Actions, row.Source, [], decision);
        await _h.Append(EventTypes.HomeRowChanged, moved, "head-moved");

        var refused = await Act("accept", expect: seen);

        Assert.Equal("SND-HOME-016", refused.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task A_card_that_moved_is_refused()
    {
        await _h.Ask();
        var seen = await _h.Seen();
        await _h.MoveCard();

        var refused = await Act("accept", expect: seen);

        Assert.Equal("SND-HOME-019", refused.Error.Code);
        Assert.Contains("crd-1@v2", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task A_session_may_not_settle_a_decision()
    {
        await _h.Ask();
        var seen = await _h.Seen();
        using var session = _h.Slice.Callers.Enter(A.Caller().Session().InRepo("demo").Build());

        var refused = await _h.Acts().Handle(new ActOnDecisionRequest(DecisionHarness.Row, "accept", seen), Token);

        Assert.Equal("SND-AUTH-002", refused.Error.Code);
        AssertNothingHappened();
    }

    [Fact]
    public async Task A_clarification_is_kept_with_the_question_and_leaves_it_open()
    {
        await _h.Ask();

        _ = (await Act("clarify", text: "Which two tests?")).Value;
        _h.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        _ = (await Act("clarify", text: "And since when?")).Value;
        await _h.Project();

        var ask = (await _h.Asks().Read(await _h.Held(), Token)).Value!;   // why: the row is a decision
        Assert.Equal("And since when?", ask.Clarification?.Text);
        Assert.Equal(HomeState.Open, (await _h.Held()).State);
        Assert.Null(ask.CannotAnswer);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task A_deferred_decision_is_snoozed_until_the_time_and_sends_nothing()
    {
        await _h.Ask();
        var until = _h.Slice.Clock.GetUtcNow().AddHours(3);

        var done = await Act("defer", until: until);
        await _h.Project();

        var row = await _h.Held();
        Assert.Equal((HomeState.Snoozed, until), (row.State, row.SnoozeUntil));
        Assert.Equal(until, done.Value.Until);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(366)]
    public async Task A_defer_to_the_past_or_past_a_year_is_refused(int days)
    {
        await _h.Ask();

        var refused = await Act("defer", until: _h.Slice.Clock.GetUtcNow().AddDays(days));

        Assert.Equal("SND-HOME-008", refused.Error.Code);
        AssertNothingHappened();
    }

    [Fact]
    public async Task The_owner_answers_an_aw_meta_question_and_aw_meta_gets_the_text()
    {
        await _h.Raise(DecisionAsksTests.MetaQuestion());
        var seen = await _h.Seen(DecisionAsksTests.MetaRow);

        var answer = await Send(new ActOnDecisionRequest(DecisionAsksTests.MetaRow, "choose", seen, Text: "7480"));

        Assert.True(answer.IsSuccess);
        Assert.Equal(("default", 7, "7480"), Assert.Single(_h.MetaAnswers.Answers));
    }

    [Fact]
    public async Task A_session_may_not_answer_an_aw_meta_question()
    {
        await _h.Raise(DecisionAsksTests.MetaQuestion());
        var seen = await _h.Seen(DecisionAsksTests.MetaRow);
        using var session = _h.Slice.Callers.Enter(A.Caller().Session().InRepo("demo").Build());

        var refused = await _h.Acts().Handle(new ActOnDecisionRequest(DecisionAsksTests.MetaRow, "choose", seen, Text: "7480"), Token);

        Assert.Equal("SND-AUTH-002", refused.Error.Code);
        Assert.Empty(_h.MetaAnswers.Answers);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad\u0007text")]
    public async Task An_aw_meta_answer_with_no_text_or_a_control_character_is_refused(string text)
    {
        await _h.Raise(DecisionAsksTests.MetaQuestion());
        var seen = await _h.Seen(DecisionAsksTests.MetaRow);

        var refused = await Send(new ActOnDecisionRequest(DecisionAsksTests.MetaRow, "choose", seen, Text: text));

        Assert.True(refused.IsError);
        Assert.Empty(_h.MetaAnswers.Answers);
    }

    [Fact]
    public async Task An_aw_meta_answer_is_not_accepted_as_a_default()
    {
        await _h.Raise(DecisionAsksTests.MetaQuestion());
        var seen = await _h.Seen(DecisionAsksTests.MetaRow);

        var refused = await Send(new ActOnDecisionRequest(DecisionAsksTests.MetaRow, "accept", seen));

        Assert.True(refused.IsError);
        Assert.Empty(_h.MetaAnswers.Answers);
    }

    [Fact]
    public async Task An_aw_meta_question_can_still_be_put_off()
    {
        await _h.Raise(DecisionAsksTests.MetaQuestion());
        var seen = await _h.Seen(DecisionAsksTests.MetaRow);

        var defer = await Send(new ActOnDecisionRequest(DecisionAsksTests.MetaRow, "defer", seen, Until: _h.Slice.Clock.GetUtcNow().AddHours(1)));

        Assert.True(defer.IsSuccess);
        Assert.Empty(_h.MetaAnswers.Answers);
    }

    [Fact]
    public async Task A_row_that_is_not_there_is_not_found()
    {
        await _h.Ask();

        var missing = await Send(new ActOnDecisionRequest(HomeRowId.From("need:run:none@1:1/ask"), "accept", new DecisionExpect("1", "x")));

        Assert.Equal("SND-HOME-002", missing.Error.Code);
    }

    [Fact]
    public void The_act_is_the_owners_and_waits_for_the_views()
    {
        var row = Assert.Single(HomeRows.All);

        Assert.Equal(("ActOnDecision", "POST", "/sindri/home/rows/{id}/act"), (row.Action.Value, row.Method, row.Route));
        Assert.True(row is { SessionOk: false, ReadsViews: true });
    }

    private void AssertNothingHappened()
    {
        Assert.Empty(_h.Answerer.Answers);
        Assert.Equal(EventTypes.HomeRowRaised, _h.Types()[^1]);
    }

    // The open decisions the board shows on the one card.
    private async Task<IReadOnlyList<HomeRowId>?> OnCard()
    {
        var card = (await _h.Views.Views.Get<BoardCardRow>(ViewNames.BoardCards, "crd-1", Token)).Value!;   // why: the harness added it
        var board = (await _h.Views.Views.Get<BoardRow>(ViewNames.Boards, DecisionHarness.Board.Value, Token)).Value!;   // why: as above
        var composed = new ComposedBoard(board, [new BoardCardView(card, Pr: null, [], [])], [], LeftBehind: 0, Github: null);
        return Assert.Single((await CardDecisions.Join(composed, _h.Views.Views, A.Caller().Human().Build(), Token)).Value.Cards).Decisions;
    }

    private async Task<Result<ActOnDecisionResponse>> Act(string action, string? choice = null, string? text = null, DateTimeOffset? until = null, DecisionExpect? expect = null) =>
        await Send(new ActOnDecisionRequest(DecisionHarness.Row, action, expect ?? await _h.Seen(), choice, text, until));

    private async Task<Result<ActOnDecisionResponse>> Send(ActOnDecisionRequest request)
    {
        using var human = _h.Human();
        return await _h.Acts().Handle(request, Token);
    }
}
