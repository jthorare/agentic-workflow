using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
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

    [Fact]
    public async Task A_card_without_an_override_runs_column_skills_with_the_profiles_workflow_agent_target()
    {
        var (w, _, columns) = await Columns(agent: AgentId.From("codex"));
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var sent = await columns.Send(Champion(Entry), Token);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("codex", "$" + Line42[1..]), (asked.Target.Value, asked.Say));
    }

    [Fact]
    public async Task A_transient_invalid_profile_keeps_a_queued_codex_column_skill_instead_of_cancelling_it()
    {
        var (w, card, columns) = await Columns(agent: AgentId.From("codex"));
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = OpenRun(w, card);
        var queued = await columns.Send(Champion(Entry), Token);
        Assert.Equal("queued", queued.Value.Outcome);

        var saved = w.Slice.Profiles.Live;
        w.Slice.Profiles.Live = SindriErrors.ProfileInvalid.With("bad yaml");
        var pass = await card.Delivery.Pass(Token);

        Assert.True(pass.IsError);
        Assert.Equal("SND-PROFILE-002", pass.Error.Code);
        Assert.Equal("$" + Line42[1..], Assert.Single((await w.Wakes.Open(_card, Token)).Value).Payload);

        w.Slice.Profiles.Live = saved;
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal("$" + Line42[1..], Assert.Single((await w.Wakes.Open(_card, Token)).Value).Payload);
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

    [Fact]
    public async Task A_live_codex_without_turn_reports_gets_the_column_skill_once_in_its_own_terminal()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var asked = await AskedFor(w, card, columns, "codex");
        card.Views.Launches.Add(Running(asked) with { Target = asked.Target });
        var skill = Champion("column:Doing:1:1:2");

        var sent = await columns.Send(skill, Token);
        var again = await columns.Send(skill, Token);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : null);
        Assert.Equal(("delivered", "delivered"), (sent.Value.Outcome, again.Value.Outcome));
        Assert.Equal([asked.Launch], w.Terminal.SentTo);
        Assert.Equal(["$" + Line42[1..]], w.Terminal.Sent);
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
        _ = Assert.Single(await Requests(w));
    }

    [Theory]
    [InlineData(CardReplySend.Asking)]
    [InlineData(CardReplySend.Draft)]
    [InlineData(CardReplySend.Refused)]
    public async Task A_codex_skill_waits_for_the_prompt_then_goes_in_once(CardReplySend blocked)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var asked = await AskedFor(w, card, columns, "codex");
        card.Views.Launches.Add(Running(asked) with { Target = asked.Target });
        w.Terminal.Next = blocked;
        var skill = Champion("column:Doing:1:1:2");

        var waiting = await columns.Send(skill, Token);

        Assert.Equal("queued", waiting.Value.Outcome);
        Assert.Equal(CardWakeState.Waiting, Assert.Single((await w.Wakes.Open(_card, Token)).Value).State);
        w.Terminal.Next = CardReplySend.Sent;
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal("delivered", (await columns.Send(skill, Token)).Value.Outcome);
        Assert.Equal([asked.Launch, asked.Launch], w.Terminal.SentTo);
        _ = Assert.Single(await Requests(w));
    }

    [Theory]
    [InlineData("codex", false, "$prChampion")]
    [InlineData("antigravity", true, "/prChampion")]
    [InlineData("antigravity", false, "/prChampion")]
    public async Task An_agent_that_gets_messages_only_in_its_terminal_is_refused_and_nothing_waits(string agent, bool live, string typed)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var asked = await AskedFor(w, card, columns, agent);
        var row = Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From(agent) };
        card.Views.Launches.Add(live ? row with { Ended = null } : row);
        var newer = "LCH-" + new string('8', 32);
        card.Views.Launches.Add(row with { Id = LaunchId.From(newer), State = LaunchState.Failed, Sequence = 9 });   // a resume that failed changes nothing
        card.Cards.Card = card.Cards.Card with { Agent = null };

        var refused = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal("SND-WAKE-018", refused.Error.Code);
        Assert.Contains($"runs {typed}, and the {(agent == "codex" ? "Codex" : "Antigravity")} agent of this card gets messages only in its terminal", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
        Assert.Empty(w.Terminal.Sent);
    }

    [Theory]
    [InlineData("codex", "$prChampion")]
    [InlineData("antigravity", "/prChampion")]
    public async Task An_in_flight_terminal_only_start_is_refused_and_nothing_waits(string agent, string typed)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var asked = await AskedFor(w, card, columns, agent);
        card.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From(agent), State = LaunchState.Requested, SessionId = null, Ended = null });

        var refused = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal("SND-WAKE-018", refused.Error.Code);
        Assert.Contains($"runs {typed}, and the {(agent == "codex" ? "Codex" : "Antigravity")} agent of this card gets messages only in its terminal", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
        Assert.Empty(w.Terminal.Sent);
    }

    [Theory]
    [InlineData("codex", null)]
    [InlineData(null, "codex")]
    [InlineData(null, "cursor")]
    public async Task A_kept_line_is_dropped_when_the_card_gets_an_agent_that_runs_another_form(string? before, string? after)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var failed = await AskedFor(w, card, columns, before, settle: false);
        card.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = failed.Launch, Item = failed.Item, State = LaunchState.Failed });
        card.Cards.Card = card.Cards.Card with { Agent = after };

        var again = await columns.Send(Champion(Entry), Token);

        Assert.Equal("cancelled", again.Value.Outcome);
        _ = Assert.Single(await Requests(w));
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
    }

    [Theory]
    [InlineData("codex", LaunchState.Started, false)]
    [InlineData("codex", LaunchState.Requested, false)]
    [InlineData("antigravity", LaunchState.Started, true)]
    public async Task A_waiting_line_is_dropped_when_a_terminal_only_agent_holds_the_card(string agent, LaunchState state, bool live)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Cards.Card = card.Cards.Card with { Agent = agent };
        _ = OpenRun(w, card);
        var queued = await columns.Send(Champion(Entry), Token);
        Assert.Equal("queued", queued.Value.Outcome);

        card.Views.Runs.Clear();
        card.Views.Launches.Clear();
        var other = LaunchId.From("LCH-" + new string('7', 32));
        card.Cards.Linked.Add(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(agent, other)));
        var row = Ended(SessionEndReason.Exit) with { Id = other, Target = AgentId.From(agent), State = state };
        card.Views.Launches.Add(state == LaunchState.Requested ? row with { SessionId = null, Ended = null } : live ? row with { Ended = null } : row);

        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("cancelled", (await columns.Send(Champion(Entry), Token)).Value.Outcome);
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
        Assert.Empty(w.Terminal.Sent);
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public async Task A_carried_line_for_a_starting_terminal_only_agent_is_not_dropped_on_repeat(string agent)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var asked = await AskedFor(w, card, columns, agent, settle: false);
        card.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From(agent), State = LaunchState.Requested, SessionId = null, Ended = null });

        var again = await columns.Send(Champion(Entry), Token);

        Assert.Equal("queued", again.Value.Outcome);
        _ = Assert.Single((await w.Wakes.Open(_card, Token)).Value);
    }

    // the card's first agent, asked for by a column's line; settled: the line has gone in
    private static async Task<ItemOpenRequested> AskedFor(World w, Never card, IColumnSkills columns, string? agent, bool settle = true)
    {
        card.Cards.Card = card.Cards.Card with { Agent = agent };
        _ = await columns.Send(Champion(Entry), Token);
        foreach (var kept in settle ? (await w.Wakes.Open(_card, Token)).Value : [])
        {
            _ = await w.Wakes.Cancel(kept.Request, Token);
        }

        return Assert.Single(await Requests(w));
    }
}
