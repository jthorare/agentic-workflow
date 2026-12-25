using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 5251: the card's decision is read with its effects, nothing is sent until the owner confirms one, and a refusal says why.</summary>
[Lane(TestLane.Unit)]
public sealed class CardDecisionTests
{
    private const string Id = "need:meta:default/q7";
    private const string Card = "crd_1";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.Parse("2026-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
    private readonly List<Uri> _acted = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<CardDecisionViewModel> Read()
    {
        var decision = new CardDecisionViewModel(_server, _clock, _acted.Add);
        await decision.Follow(_url, Card, [Id], Token);
        return decision;
    }

    private static DecisionMove Move(CardDecisionViewModel decision, string action) => decision.Moves.Single(m => string.Equals(m.Action, action, StringComparison.Ordinal));

    [Fact]
    public async Task A_decision_offers_what_the_server_offers_and_sends_nothing_by_itself()
    {
        var decision = await Read();

        Assert.Equal(["choose", "clarify", "defer"], decision.Moves.Select(m => m.Action), StringComparer.Ordinal);
        Assert.Equal((true, false, 0), (decision.HasAsk, decision.IsPending, _server.DecisionActs.Count));
    }

    [Fact]
    public async Task Picking_names_the_effect_and_the_target_and_still_sends_nothing()
    {
        var decision = await Read();

        decision.Pick(Move(decision, "defer"));

        Assert.StartsWith("Takes this decision off Home", decision.PendingText, StringComparison.Ordinal);
        Assert.Contains("aw-meta-owner q7", decision.PendingText, StringComparison.Ordinal);
        Assert.Empty(_server.DecisionActs);
    }

    [Fact]
    public async Task Confirming_sends_the_act_with_the_versions_that_were_read()
    {
        var decision = await Read();
        decision.Text = "Which instance?";
        decision.Pick(Move(decision, "clarify"));

        await decision.Confirm(Token);

        var (id, body) = Assert.Single(_server.DecisionActs);
        Assert.Equal((Id, "clarify", "Which instance?", "1790000000", "3814d210398f08f3"), (id, body.Action, body.Text, body.Expect.Ask, body.Expect.Evidence));
        Assert.Equal((false, string.Empty, 1), (decision.IsPending, decision.ErrorText, _acted.Count));
        Assert.StartsWith("Keeps what you ask", decision.DoneText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Later_puts_it_off_until_the_same_time_tomorrow()
    {
        var decision = await Read();
        decision.Pick(Move(decision, "defer"));

        await decision.Confirm(Token);

        Assert.Equal(_clock.GetUtcNow().AddDays(1), Assert.Single(_server.DecisionActs).Body.Until);
    }

    [Fact]
    public async Task A_refused_act_says_why_and_keeps_the_typed_words()
    {
        _server.DecisionActAnswer = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-HOME-016", "the evidence changed since you read it");
        var decision = await Read();
        decision.Text = "Which instance?";
        decision.Pick(Move(decision, "clarify"));

        await decision.Confirm(Token);

        Assert.Contains("the evidence changed", decision.ErrorText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal((false, "Which instance?", 0), (decision.IsPending, decision.Text, _acted.Count));
    }

    [Fact]
    public async Task A_settled_decision_keeps_what_it_did_on_screen()
    {
        var decision = await Read();
        decision.Pick(Move(decision, "defer"));
        var settled = JsonNode.Parse(GoldenFiles.Api("home-rows-id", "decision"))!;
        _ = settled.AsObject().Remove("ask");
        _server.HomeRowAnswer = new RouteAnswer(HttpStatusCode.OK, settled.ToJsonString());

        await decision.Confirm(Token);

        Assert.Equal((false, true, true), (decision.HasAsk, decision.HasDone, decision.IsShown));
    }

    [Fact]
    public async Task Confirm_with_an_emptied_box_says_words_are_needed_and_sends_nothing()
    {
        var decision = await Read();
        decision.Text = "Which instance?";
        decision.Pick(Move(decision, "clarify"));
        decision.Text = "  ";

        await decision.Confirm(Token);

        Assert.Empty(_server.DecisionActs);
        Assert.NotEmpty(decision.ErrorText);
        Assert.False(decision.IsPending);
    }

    [Fact]
    public async Task A_newer_question_drops_what_was_picked()
    {
        var decision = await Read();
        decision.Pick(Move(decision, "defer"));
        var newer = JsonNode.Parse(GoldenFiles.Api("home-rows-id", "decision"))!;
        newer["ask"]!["expect"]!["ask"] = "1790000001";
        _server.HomeRowAnswer = new RouteAnswer(HttpStatusCode.OK, newer.ToJsonString());

        await decision.Follow(_url, Card, [Id], Token);
        await decision.Confirm(Token);

        Assert.False(decision.IsPending);
        Assert.Empty(_server.DecisionActs);
    }

    private static RouteAnswer Served(Action<JsonNode> change)
    {
        var served = JsonNode.Parse(GoldenFiles.Api("home-rows-id", "decision"))!;
        change(served);
        return new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
    }

    [Fact]
    public async Task A_button_that_takes_no_words_says_so_and_keeps_them()
    {
        var decision = await Read();
        decision.Text = "Only after the backup";
        decision.Pick(Move(decision, "defer"));
        var pending = decision.PendingText;

        await decision.Confirm(Token);

        Assert.Contains("not sent with this button", pending, StringComparison.Ordinal);
        Assert.Null(Assert.Single(_server.DecisionActs).Body.Text);
        Assert.Equal("Only after the backup", decision.Text);
    }

    [Fact]
    public async Task What_an_answer_did_stays_until_another_card_is_shown()
    {
        var decision = await Read();
        decision.Pick(Move(decision, "defer"));
        await decision.Confirm(Token);

        await decision.Follow(_url, Card, [], Token);
        var same = (decision.HasDone, decision.IsShown, decision.HasAsk);
        await decision.Follow(_url, "crd_2", [], Token);

        Assert.Equal((true, true, false), same);
        Assert.Equal((false, false), (decision.HasDone, decision.IsShown));
    }

    [Fact]
    public async Task A_decision_that_closed_loses_its_buttons_and_the_pick()
    {
        var decision = await Read();
        decision.Pick(Move(decision, "defer"));
        _server.HomeRowAnswer = Served(static row =>
        {
            row["ask"]!["effects"] = new JsonArray();
            row["ask"]!["cannotAnswer"] = "The question stopped waiting.";
        });

        await decision.Follow(_url, Card, [Id], Token);

        Assert.Empty(decision.Moves);
        Assert.False(decision.IsPending);
    }

    [Fact]
    public async Task A_decision_that_cant_be_answered_here_still_offers_what_the_server_serves()
    {
        _server.HomeRowAnswer = Served(static row =>
        {
            row["ask"]!["effects"]!.AsArray().RemoveAt(0);
            row["ask"]!["cannotAnswer"] = "Sindri can't answer this decision yet.";
        });

        var decision = await Read();

        Assert.Equal(["clarify", "defer"], decision.Moves.Select(m => m.Action), StringComparer.Ordinal);
        Assert.True(decision.HasCannot);
    }

    [Fact]
    public async Task An_answer_that_got_no_reply_may_have_been_sent()
    {
        _server.DecisionActAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-UI-002", "no answer in time");
        var decision = await Read();
        decision.Text = "Which instance?";
        decision.Pick(Move(decision, "clarify"));

        await decision.Confirm(Token);

        Assert.Contains("may have been sent", decision.ErrorText, StringComparison.Ordinal);
        Assert.Equal(("Which instance?", 1), (decision.Text, _acted.Count));
    }

    [Fact]
    public async Task Typed_words_come_back_with_their_card()
    {
        var decision = await Read();
        decision.Text = "half a sentence";

        await decision.Follow(_url, "crd_2", [], Token);
        var away = decision.Text;
        await decision.Follow(_url, Card, [Id], Token);

        Assert.Equal((string.Empty, "half a sentence"), (away, decision.Text));
    }

    [Fact]
    public async Task A_decision_that_cant_be_read_says_so()
    {
        _server.HomeRowAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-HOME-000", "views are rebuilding");

        var decision = await Read();

        Assert.Contains("views are rebuilding", decision.ErrorText, StringComparison.OrdinalIgnoreCase);
        Assert.True(decision.IsShown);
    }

    [Fact]
    public async Task The_first_decision_the_card_face_doesnt_answer_is_shown_and_the_rest_are_counted()
    {
        _server.HomeRowAnswers["need:face"] = Served(static row => row["ask"]!["target"]!["run"] = "card-plan@1:3");
        var decision = new CardDecisionViewModel(_server, _clock, _acted.Add) { OnCardFace = static run => string.Equals(run, "card-plan@1:3", StringComparison.Ordinal) };

        await decision.Follow(_url, Card, ["need:face", Id], Token);
        var past = (decision.HasAsk, decision.MoreText);
        await decision.Follow(_url, Card, [Id, "need:other"], Token);

        Assert.Equal((true, string.Empty), past);
        Assert.Equal("1 more decision waits on this card.", decision.MoreText);
    }

    private static RouteAnswer Asking(string question) => Served(row => row["ask"]!["decision"] = question);

    // picks Clarify, confirms, shows another card while the send is on its way, then lets the answer arrive
    private async Task<CardDecisionViewModel> SendAndLookAway()
    {
        var decision = await Read();
        decision.Text = "Which instance?";
        decision.Pick(Move(decision, "clarify"));
        _server.DecisionActGate = new TaskCompletionSource();
        var sending = decision.Confirm(Token);
        await decision.Follow(_url, "crd_2", [], Token);
        _server.DecisionActGate.SetResult();
        await sending;
        await decision.Follow(_url, Card, [Id], Token);
        return decision;
    }

    [Fact]
    public async Task Words_that_arrived_after_another_card_was_picked_do_not_come_back_as_a_draft()
    {
        var decision = await SendAndLookAway();

        Assert.Equal(string.Empty, decision.Text);
    }

    [Fact]
    public async Task A_refusal_that_arrived_after_another_card_was_picked_shows_with_its_decision()
    {
        _server.DecisionActAnswer = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-HOME-016", "the evidence changed since you read it");

        var decision = await SendAndLookAway();

        Assert.Contains("the evidence changed", decision.ErrorText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Which instance?", decision.Text);
    }

    [Fact]
    public async Task One_decisions_refusal_names_its_question_under_the_next()
    {
        _server.DecisionActAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-UI-002", "no answer in time");
        _server.HomeRowAnswers["need:b"] = Asking("Deploy now?");
        var decision = await Read();
        decision.Pick(Move(decision, "defer"));
        await decision.Confirm(Token);

        await decision.Follow(_url, Card, ["need:b"], Token);

        Assert.Equal("Deploy now?", decision.Question);
        Assert.StartsWith("About “Which port should the second instance use?”: ", decision.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_decision_that_sorts_first_takes_neither_the_place_nor_the_words()
    {
        _server.HomeRowAnswers["need:a"] = Asking("Deploy now?");
        var decision = await Read();
        decision.Text = "the second port";
        decision.Pick(Move(decision, "choose"));

        await decision.Follow(_url, Card, ["need:a", Id], Token);

        Assert.Equal(("Which port should the second instance use?", "the second port", true), (decision.Question, decision.Text, decision.IsPending));
        Assert.Equal("1 more decision waits on this card.", decision.MoreText);
    }

    [Fact]
    public async Task A_clarification_kept_with_the_decision_is_shown()
    {
        _server.HomeRowAnswer = Served(static row => row["ask"]!["clarification"] = new JsonObject { ["text"] = "Which instance?", ["by"] = "human", ["at"] = "2026-01-01T09:30:00Z" });

        var decision = await Read();

        Assert.True(decision.HasClarification);
        Assert.Equal("You asked (human, 1 Jan 09:30): Which instance?", decision.Clarification);
    }
}
