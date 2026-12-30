using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Issue 6286: runs and live sessions linked to a card by hand appear on the composed board.</summary>
public sealed partial class BoardStartedAgentTests
{
    private const string ManualTrigger = """{"kind":"manual","payload":{}}""";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_run_linked_by_hand_populates_latest_run_and_shows_as_running(bool alsoLinkedSession)
    {
        await Start();
        var run = WorkflowRunId.From("build@1:9");
        await _h.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, WorkflowId.From("WF-" + new string('a', 32)), 1, ManualTrigger, "owner", WorkflowRunMode.Live), "manual-run");
        await Started(_first, run.Value);
        _ = (await _h.Cards().Link(new BoardCardLinking(_card, BoardCardLinkKind.Run, run.Value), Token)).Value;
        if (alsoLinkedSession)
        {
            _ = (await _h.Cards().Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, Named(_first)), Token)).Value;
            Publish(Seen("ses-9", _first, SessionState.Running));
        }

        var card = (await Board()).Cards.Single(c => c.Card.Id == _card);

        Assert.NotNull(card.LatestRun);
        Assert.Equal((run, "running", Named(_first)), (card.LatestRun.RunId, card.LatestRun.Status, card.LatestRun.LaunchSession));
        Assert.Equal([alsoLinkedSession ? Agent + "/ses-9" : Named(_first)], card.Sessions, StringComparer.Ordinal);
        Assert.Equal(CardStatusWord.Running, card.Status!.Word);
        Assert.True(card.HadAgent);
    }

    [Fact]
    public async Task A_live_unlaunched_session_linked_by_hand_shows_as_running_until_it_ends()
    {
        await Start();
        var other = await Card("Other work", "GH-77");
        _ = (await _h.Cards().Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, Agent + "/ses-ext"), Token)).Value;
        Publish(Seen("ses-ext", launch: null, SessionState.Running) with { Title = "GH-77 refactor", Host = new HostInfo("rex", "Rex") { RexBlock = Block } });

        var live = await Board();
        var mine = live.Cards.Single(c => c.Card.Id == _card);

        Assert.Equal([Agent + "/ses-ext"], mine.Sessions, StringComparer.Ordinal);
        Assert.Equal((1, CardStatusWord.Running), (mine.WorkingSessions, mine.Status!.Word));
        Assert.Equal([Block], mine.RexBlocks, StringComparer.Ordinal);
        Assert.Empty(live.Cards.Single(c => c.Card.Id == other).Sessions);

        Publish();
        await Expect(0, CardStatusWord.Idle);
    }

    [Fact]
    public async Task A_linked_launch_observed_by_conversation_id_without_launch_id_counts_as_running()
    {
        await Start();
        await Running(_first);
        _h.Boards.Slice.Clock.Advance(LaunchRules.LostAfter);
        Publish(Seen("conversation", launch: null, SessionState.Running));

        await Expect(1, CardStatusWord.Running, Agent + "/conversation");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_ended_launch_does_not_reattach_from_a_stale_observed_session(bool hasLaunchId)
    {
        await Start();
        await Running(_first);
        _ = (await _h.Cards().Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, Agent + "/conversation"), Token)).Value;
        await Ended(_first);
        Publish(Seen("conversation", hasLaunchId ? _first : null, SessionState.Running));

        await Expect(0, CardStatusWord.Idle);
    }

    [Fact]
    public async Task A_pre_launch_stale_or_other_provider_snapshot_without_launch_id_does_not_suppress_starting_on_resume()
    {
        await Start();
        await Running(_first);
        await Ended(_first);
        Publish(Seen("conversation", launch: null, SessionState.Idle));

        _h.Boards.Slice.Clock.Advance(TimeSpan.FromSeconds(3));
        await Ask(_second, resumes: _first);
        await Started(_second);
        _h.Boards.Slice.Clock.Advance(TimeSpan.FromSeconds(1));

        await Expect(1, CardStatusWord.Running, Named(_second));

        var otherProvider = new ObservedSession(new SessionRef(AgentId.From("codex"), SessionId.From("conversation")), 1, 1, SessionState.Idle, StateSource.Hook, Now);
        Publish(otherProvider);
        await Expect(1, CardStatusWord.Running, Named(_second));

        var stale = new ObservedSession(new SessionRef(AgentId.From(Agent), SessionId.From("conversation")), 1, 1, SessionState.Idle, StateSource.Hook, Now.AddMinutes(-2));
        _snapshot.Publish(new SessionSnapshot([stale], [], [], Now.AddMinutes(-2)));
        await Expect(1, CardStatusWord.Running, Named(_second));
    }
}
