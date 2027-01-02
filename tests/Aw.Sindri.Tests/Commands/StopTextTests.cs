using Aw.Kernel.Testing;
using Aw.Sindri.Features.StopProcess;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri stop' never says that the agent sessions are ended when one is left or nobody knows (issue 6025).</summary>
[Lane(TestLane.Unit)]
public sealed class StopTextTests
{
    private static readonly StopProcessResponse _clean = new(1, 2, 3);

    [Fact]
    public void A_stop_of_all_agents_with_none_left_says_ended() =>
        Assert.Equal(("the agent sessions are ended", 0), StopText.Sessions(agents: true, CliPayload<Contracts.Home.Http.StopProcessResponse>.Read(_clean)));

    [Fact]
    public void A_plain_stop_says_that_the_sessions_keep_running() =>
        Assert.Equal(("agent sessions keep running; 'sindri stop --agents' ends them", 0), StopText.Sessions(agents: false, CliPayload<Contracts.Home.Http.StopProcessResponse>.Read(_clean)));

    [Fact]
    public void A_session_that_is_left_is_named_and_the_exit_code_is_1()
    {
        var (text, code) = StopText.Sessions(agents: true, CliPayload<Contracts.Home.Http.StopProcessResponse>.Read(_clean with { AgentsLeft = ["LCH-a", "LCH-b"] }));

        Assert.Equal("2 agent session(s) could NOT be ended and still run: LCH-a, LCH-b", text);
        Assert.Equal(1, code);
    }

    [Fact]
    public void An_unconfirmed_end_never_says_ended()
    {
        var (text, code) = StopText.Sessions(agents: true, CliPayload<Contracts.Home.Http.StopProcessResponse>.Read(_clean with { AgentsUnconfirmed = true }));

        Assert.DoesNotContain("are ended", text, StringComparison.Ordinal);
        Assert.Equal(1, code);
    }

    [Fact]
    public void A_session_that_tmux_could_not_be_asked_about_is_named_as_not_checked_and_never_as_ended()
    {
        var (text, code) = StopText.Sessions(agents: true, CliPayload<Contracts.Home.Http.StopProcessResponse>.Read(_clean with { AgentsUnchecked = ["LCH-a"] }));

        Assert.Equal("couldn't check 1 agent session(s), tmux did not answer, so they may still run: LCH-a", text);
        Assert.Equal(1, code);
    }
}
