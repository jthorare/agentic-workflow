using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A red check on a card's pull request reaches the card's own agent (issue 6003): in its own conversation, once per key, and never beside a second agent.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Red = "[From an event of the card's pull request. " + Fence
        + "CI is red on acme/app#4 at commit abc1234. Read the failing checks, fix them on the pull request's branch and push.";

    [Fact]
    public async Task A_red_check_waits_for_the_end_of_the_running_agents_turn()
    {
        var (w, first, asked) = await Running();

        var woken = await first.Messenger.Tell(Check(), _card, Token);
        Assert.Empty(w.Terminal.Sent);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(BoardWakeBranch.Told, woken.Value?.Branch);
        Assert.Equal([Red], w.Terminal.Sent);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task The_same_check_twice_reaches_the_agent_once()
    {
        var (w, first, asked) = await Running();

        _ = await first.Messenger.Tell(Check(), _card, Token);
        var again = await first.Messenger.Tell(Check(run: 2), _card, Token);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        _ = await first.Messenger.Tell(Check(run: 3), _card, Token);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(BoardWakeBranch.Told, again.Value?.Branch);
        Assert.Equal([Red], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_red_check_brings_back_the_ended_agents_own_conversation()
    {
        var (w, first, asked) = await Running();
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });

        var woken = await first.Messenger.Tell(Check(), _card, Token);
        _ = await first.Messenger.Tell(Check(run: 2), _card, Token);

        Assert.Equal(BoardWakeBranch.Told, woken.Value?.Branch);
        var requests = await Requests(w);
        Assert.Equal([LaunchMode.Open, LaunchMode.Resume], requests.Select(static r => r.Mode));
        Assert.Equal(asked.Launch, requests[^1].Resumes);
        var kept = Assert.Single((await w.Wakes.Open(_card, Token)).Value, static m => m.Payload.Length > 0);
        Assert.Equal((Red, "checks:abc1234"), (kept.Payload, kept.EventKey));

        first.Views.Launches.Add(Running(requests[^1]));
        _ = w.Files.Reporting.Add(requests[^1].Launch);
        Rest(w, first, requests[^1].Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Red], w.Terminal.Sent);
        Assert.Equal(requests[^1].Launch.Value, (await w.Wakes.Find(kept.Request, Token)).Value!.Launch);
    }

    [Fact]
    public async Task An_agent_that_is_not_proven_gone_gets_no_second_one_beside_it()
    {
        var (w, first, asked) = await Running();
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Lost) with { Id = asked.Launch, Item = asked.Item });

        var woken = await first.Messenger.Tell(Check(), _card, Token);

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Value?.Branch, woken.Value?.AskAgain));
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task A_card_that_never_had_an_agent_leaves_the_workflow_to_start_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = first.Waker();

        var woken = await first.Messenger.Tell(Check(), _card, Token);

        Assert.True(woken.IsSuccess, woken.IsError ? woken.Error.Message : null);
        Assert.Null(woken.Value);
        Assert.Empty(await Requests(w));
    }

    private static BoardWakeAsk Check(int run = 1) =>
        new(WorkflowRunId.Of(WorkflowSlug.From("event-pr-ci-failed"), 1, run), NodeId.From("wake"), "acme/app#4", "abc1234");
}
