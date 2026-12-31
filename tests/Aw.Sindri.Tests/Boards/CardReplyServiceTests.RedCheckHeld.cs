using System.Globalization;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What a red check's line does when something beside the card's own agent is in its way (issue 6003).</summary>
public sealed partial class CardReplyServiceTests
{
    // why: the workflow would start a new agent, which knows nothing of the card's conversation
    [Fact]
    public async Task A_linked_session_Sindri_did_not_start_does_not_hide_the_cards_own_conversation()
    {
        var (w, first, asked) = await Running();
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code:11111111-1111-4111-8111-111111111111"), Token);

        var woken = await first.Messenger.Tell(Check(), _card, Token);

        Assert.Equal(BoardWakeBranch.Told, woken.Value?.Branch);
        var requests = await Requests(w);
        Assert.Equal([LaunchMode.Open, LaunchMode.Resume], requests.Select(static r => r.Mode));
        Assert.Equal(asked.Launch, requests[^1].Resumes);
    }

    // why: a commit fires one event, so a step that fails here never tells it, also after a person has released the message
    [Theory]
    [InlineData("uncertain")]
    [InlineData("full")]
    public async Task A_queue_that_takes_no_line_now_is_asked_again(string queue)
    {
        var (w, first, _) = await Running();
        var uncertain = string.Equals(queue, "uncertain", StringComparison.Ordinal);
        for (var i = 0; i < (uncertain ? 1 : 32); i++)
        {
            _ = await w.Wakes.Add(new NewCardWake(_card, string.Create(CultureInfo.InvariantCulture, $"earlier-{i}"), "hash", "an earlier line", "owner"), Token);
        }

        if (uncertain)
        {
            _ = await w.Wakes.Next(_card, "earlier-0", Token);
            Assert.True((await w.Wakes.Settle("earlier-0", proven: false, Token)).IsSuccess);
        }

        var woken = await first.Messenger.Tell(Check(), _card, Token);

        Assert.True(woken.IsSuccess, woken.IsError ? woken.Error.Message : null);
        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Value?.Branch, woken.Value?.AskAgain));
    }

    [Fact]
    public async Task A_line_that_waits_for_an_older_head_is_taken_back_when_a_newer_head_is_told()
    {
        var (w, first, asked) = await Running();

        _ = await first.Messenger.Tell(Check(), _card, Token);
        _ = await first.Messenger.Tell(Check(run: 2) with { HeadSha = "def5678", HeadSeen = true }, _card, Token);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Contains("def5678", Assert.Single(w.Terminal.Sent), StringComparison.Ordinal);
    }

    // why: with no answer from the forge an old request can't know that it is old
    [Fact]
    public async Task A_request_whose_head_the_forge_did_not_confirm_takes_back_no_other_line()
    {
        var (w, first, _) = await Running();
        _ = await first.Messenger.Tell(Check(run: 2) with { HeadSha = "def5678", HeadSeen = true }, _card, Token);

        _ = await first.Messenger.Tell(Check(), _card, Token);

        var kept = (await w.Wakes.Open(_card, Token)).Value.Where(static m => m.EventKey is not null).Select(static m => m.EventKey);
        Assert.Equal(["checks:def5678", "checks:abc1234"], kept, StringComparer.Ordinal);
    }
}
