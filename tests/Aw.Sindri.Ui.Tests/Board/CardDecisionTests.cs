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

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.Parse("2026-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
    private readonly List<Uri> _acted = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<CardDecisionViewModel> Read()
    {
        var decision = new CardDecisionViewModel(_server, _clock, _acted.Add);
        await decision.Follow(_url, Id, Token);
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
    public async Task A_newer_question_drops_what_was_picked()
    {
        var decision = await Read();
        decision.Pick(Move(decision, "defer"));
        var newer = JsonNode.Parse(GoldenFiles.Api("home-rows-id", "decision"))!;
        newer["ask"]!["expect"]!["ask"] = "1790000001";
        _server.HomeRowAnswer = new RouteAnswer(HttpStatusCode.OK, newer.ToJsonString());

        await decision.Follow(_url, Id, Token);
        await decision.Confirm(Token);

        Assert.False(decision.IsPending);
        Assert.Empty(_server.DecisionActs);
    }
}
