using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A scan that lists an agent and could not read what it does: its launch's files say it, as they do for the card's seat.</summary>
public sealed partial class BoardStartedAgentTests
{
    private ObservedSession Unread() => Seen("ses-1", _first, SessionState.Unknown) with { Source = StateSource.None };

    private ObservedSession Guessed() => Seen("ses-1", _first, SessionState.Idle) with { Source = StateSource.Transcript, Estimated = true };

    private async Task Hooked()
    {
        await Start();
        await Running(_first);
        _ = _files.Reporting.Add(_first);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_agent_in_a_turn_reads_as_running_when_its_state_was_not_read(bool unread)
    {
        await Hooked();
        Publish(unread ? Unread() : Guessed());

        await Expect(1, CardStatusWord.Running, Agent + "/ses-1");
    }

    [Fact]
    public async Task An_agent_in_a_turn_reads_as_running_when_the_scans_stopped()
    {
        await Hooked();
        Publish(Seen("ses-1", _first, SessionState.Running));
        _h.Boards.Slice.Clock.Advance(TimeSpan.FromSeconds(61));

        await Expect(1, CardStatusWord.Running, Agent + "/ses-1");
    }

    [Fact]
    public async Task An_unread_agent_whose_turn_ended_reads_as_idle()
    {
        await Hooked();
        _files.EndTurn(_first, Now);
        Publish(Unread());

        await Expect(0, CardStatusWord.Idle, Agent + "/ses-1");
    }

    [Fact]
    public async Task An_unread_agent_that_waits_for_a_person_does_not_read_as_running()
    {
        await Hooked();
        _files.MarkOwnerWaiting(_first, waiting: true);
        Publish(Unread());

        await Expect(0, CardStatusWord.Idle, Agent + "/ses-1");
    }

    [Fact]
    public async Task An_unread_agent_that_reports_no_turns_does_not_read_as_running()
    {
        await Start();
        await Running(_first);
        Publish(Unread());

        await Expect(0, CardStatusWord.Idle, Agent + "/ses-1");
    }

    // what the scan did read stands, whatever a left-over file says
    [Fact]
    public async Task An_agent_read_as_idle_stays_idle()
    {
        await Hooked();
        Publish(Seen("ses-1", _first, SessionState.Idle));

        await Expect(0, CardStatusWord.Idle, Agent + "/ses-1");
    }
}
