using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card says that its agent ended and can be resumed without being opened.</summary>
public sealed partial class BoardStartedAgentTests
{
    private async Task<bool> SaysEnded()
    {
        var card = (await Board()).Cards.Single(c => c.Card.Id == _card);
        return card.AgentEnded;
    }

    // an agent of the card that ran and stopped for this reason, and a later scan without it
    private async Task Stopped(SessionEndReason reason, string? run = null)
    {
        await Start();
        await Ask(_first);
        await Started(_first, run);
        await _h.Record(EventTypes.SessionEnded, new SessionEnded(_first, reason, 0), "ended:" + _first.Value);
        Publish();
    }

    [Theory]
    [InlineData(SessionEndReason.Exit, true)]
    [InlineData(SessionEndReason.Limit, true)]
    [InlineData(SessionEndReason.Interrupted, true)]
    [InlineData(SessionEndReason.Lost, true)]
    [InlineData(SessionEndReason.Idle, false)]
    public async Task An_agent_that_stopped_reads_as_ended_when_it_is_proven_gone(SessionEndReason reason, bool ended)
    {
        await Stopped(reason);

        Assert.Equal(ended, await SaysEnded());
    }

    [Theory]
    [InlineData(CardWakeState.Uncertain, "SND-WAKE-008")]
    [InlineData(CardWakeState.Waiting, null)]
    public async Task The_column_of_an_ended_agent_carries_the_refusal_of_the_opened_card(CardWakeState state, string? code)
    {
        const string message = "11111111-1111-4111-8111-111111111111";
        await Stopped(SessionEndReason.Exit);
        _wakes.Waiting.Add(new CardWake(_card, message, "hash", "go on", state));

        var card = (await Board()).Cards.Single(c => c.Card.Id == _card);

        Assert.Equal((true, code), (card.AgentEnded, card.ResumeRefusal?.Code));
        Assert.Equal(code is not null, card.ResumeRefusal?.Fix.Contains($"sindri board card reply {_card.Value} --release {message}", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task A_card_whose_messages_cannot_be_read_is_left_out_of_the_ended_ones_and_the_board_still_reads()
    {
        await Stopped(SessionEndReason.Exit);
        _wakes.Unopenable = SindriErrors.InvalidInput.With("no read");

        var card = (await Board()).Cards.Single(c => c.Card.Id == _card);

        Assert.False(card.AgentEnded);
    }

    [Fact]
    public async Task A_card_where_no_agent_ran_does_not_read_as_ended()
    {
        await Start();
        Assert.False(await SaysEnded());

        await Ask(_first);
        _h.Boards.Slice.Clock.Advance(LaunchRules.Deadline);

        Assert.False(await SaysEnded());
    }

    [Fact]
    public async Task A_running_agent_does_not_read_as_ended()
    {
        await Start();
        await Running(_first);
        Publish(Seen("ses-1", _first, SessionState.Running));

        Assert.False(await SaysEnded());
    }

    [Fact]
    public async Task A_resume_takes_the_word_away_until_the_new_agent_ends()
    {
        await Stopped(SessionEndReason.Exit);
        await Ask(_second, resumes: _first);
        Assert.False(await SaysEnded());

        await Started(_second);
        Assert.False(await SaysEnded());

        await Ended(_second);
        Assert.True(await SaysEnded());
    }

    [Theory]
    [InlineData("SND-LAUNCH-006", false)]
    [InlineData("SND-LAUNCH-009", true)]
    public async Task A_failed_resume_ends_the_word_only_when_the_conversation_is_lost(string code, bool ended)
    {
        await Stopped(SessionEndReason.Exit);
        var next = CardAgentResume.Id(_first, 0);
        await _h.Record(EventTypes.ItemOpenRequested, new ItemOpenRequested(next, _item, LaunchMode.Resume, AgentId.From(Agent), "default") { Resumes = _first }, "asked:" + next.Value);
        await _h.Record(EventTypes.LaunchFailed, new LaunchFailed(next, _item, code, "no"), "failed:" + next.Value);

        Assert.Equal(ended, await SaysEnded());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Beside_a_session_Sindri_did_not_start_it_does_not_read_as_ended(bool reportsTurnEnds)   // why: no wake resumes from there
    {
        await Stopped(SessionEndReason.Exit);
        _ = (await _h.Cards().Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, Agent + "/ses-other"), Token)).Value;
        if (reportsTurnEnds)
        {
            _ = _files.Reporting.Add(_first);
        }

        Assert.False(await SaysEnded());
    }

    [Fact]
    public async Task A_workflow_steps_ended_agent_does_not_read_as_ended()   // why: no wake resumes a step's agent
    {
        await Stopped(SessionEndReason.Exit, run: "build@1:1");
        _ = _files.Reporting.Add(_first);

        Assert.False(await SaysEnded());
    }

    [Fact]
    public async Task A_linked_launch_that_the_launches_view_does_not_show_yet_keeps_the_card_quiet()
    {
        await Stopped(SessionEndReason.Exit);
        _ = (await _h.Cards().Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, Agent + "/snd-" + _second.Value), Token)).Value;
        _ = _files.Reporting.Add(_first);

        Assert.False(await SaysEnded());
    }

    [Fact]
    public async Task A_card_with_an_open_run_does_not_read_as_ended()
    {
        await Stopped(SessionEndReason.Exit);
        var trigger = $$$"""{"kind":"board_binding","payload":{"cardId":"{{{_card.Value}}}"}}""";
        await _h.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(WorkflowRunId.From("build@1:1"), WorkflowId.From("WF-" + new string('a', 32)), 1, trigger, "owner", WorkflowRunMode.Live), "run");

        Assert.False(await SaysEnded());
    }

    [Fact]
    public async Task A_hands_off_card_does_not_read_as_ended()
    {
        await Stopped(SessionEndReason.Exit);
        _ = (await _h.Cards().SetHandsOff(new BoardCardFlagging(_card, HandsOff: true), Token)).Value;

        Assert.False(await SaysEnded());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // beside a session Sindri did not start
    public async Task An_agent_that_never_wrote_a_conversation_does_not_read_as_ended(bool beside)
    {
        await Stopped(SessionEndReason.Exit);
        _ = _transcripts.Without("conversation");
        if (beside)
        {
            _ = (await _h.Cards().Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, Agent + "/ses-other"), Token)).Value;
            _ = _files.Reporting.Add(_first);
        }

        Assert.False(await SaysEnded());
    }

    [Fact]
    public async Task A_missing_conversation_is_looked_for_once_per_launch()
    {
        await Stopped(SessionEndReason.Exit);
        _ = _transcripts.Without("conversation");
        Assert.False(await SaysEnded());

        _ = _transcripts.With("conversation", Now);

        Assert.False(await SaysEnded());
    }

    [Fact]
    public async Task A_start_that_failed_shows_on_the_card_until_the_next_one()
    {
        await Start();
        await Ask(_first);
        await _h.Record(EventTypes.LaunchFailed, new LaunchFailed(_first, _item, "SND-LAUNCH-009", "the launcher did not answer within its limit"), "launch.outcome:" + _first.Value);

        var status = (await Board()).Cards.Single(c => c.Card.Id == _card).Status!;
        Assert.Equal((CardStatusWord.Stopped, CardStatusTone.Failed, "Stopped · the agent didn't start"), (status.Word, status.Tone, status.Line));

        _h.Boards.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        await Ask(_second);
        await Expect(1, CardStatusWord.Running, Named(_second));
    }
}
