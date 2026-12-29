using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column's skill on a card of another agent than Claude Code (issue 6782): each gets the line in the form its own app runs.</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("claude-code", '/')]
    [InlineData("antigravity", '/')]
    [InlineData("codex", '$')]
    public async Task A_cards_first_agent_gets_the_skill_in_the_form_it_runs(string agent, char trigger)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Cards.Card = card.Cards.Card with { Agent = agent };

        var sent = await columns.Send(Champion(Entry), Token);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal((agent, trigger + Line42[1..]), (asked.Target.Value, asked.Say));
    }

    [Theory]
    [InlineData("antigravity", '/')]
    [InlineData("codex", '$')]
    public async Task A_live_agent_that_reports_its_turns_gets_the_line_in_its_form(string agent, char trigger)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Cards.Card = card.Cards.Card with { Agent = agent };
        _ = await columns.Send(Champion(Entry), Token);
        var asked = Assert.Single(await Requests(w));
        card.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Ended = null, Target = AgentId.From(agent) });
        _ = w.Files.Reporting.Add(asked.Launch);
        w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());

        var sent = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal("delivered", sent.Value.Outcome);
        Assert.Equal([trigger + Line42[1..]], w.Terminal.Sent);
    }

    [Theory]
    [InlineData("claude-code", "Claude Code loads no skill 'prChampion'")]
    [InlineData("antigravity", "Antigravity loads no skill 'prChampion'")]
    [InlineData("codex", "Codex loads no skill 'prChampion'")]
    [InlineData("cursor", "Cursor can't run it here")]
    [InlineData("made-up", "made-up can't run it here")]
    public async Task A_card_whose_agent_has_no_such_skill_is_refused_with_the_agents_name(string agent, string says)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Cards.Card = card.Cards.Card with { Agent = agent };
        if (says.Contains("loads no skill", StringComparison.Ordinal))
        {
            _ = card.Skilled.Agents.Remove(agent);   // why: the others keep it, and theirs must not count
        }

        var refused = await columns.Send(Champion(Entry), Token);

        Assert.Equal("SND-WAKE-018", refused.Error.Code);
        Assert.Contains(says, refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
    }

    // why: a start that failed had no conversation, so the next start takes the agent the card names now
    [Fact]
    public async Task After_a_failed_start_the_line_is_for_the_agent_the_card_names_now()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await columns.Send(Champion(Entry), Token);
        var failed = Assert.Single(await Requests(w));
        card.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = failed.Launch, Item = failed.Item, State = LaunchState.Failed });
        foreach (var kept in (await w.Wakes.Open(_card, Token)).Value)
        {
            _ = await w.Wakes.Cancel(kept.Request, Token);
        }

        card.Cards.Card = card.Cards.Card with { Agent = "codex" };

        var sent = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : null);
        var asked = (await Requests(w))[1];
        Assert.Equal(("codex", "$" + Line42[1..]), (asked.Target.Value, asked.Say));
    }
}
