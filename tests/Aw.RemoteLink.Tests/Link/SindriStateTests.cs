using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

public sealed class SindriStateTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_computer_with_no_sindri_command_ends_with_SindriNotInstalled()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.SindriInstalled = false;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.SindriNotInstalled, state.Failure);
        Assert.Equal(0, f.Transport.ForwardsOpened);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_computer_where_sindri_is_not_running_ends_with_SindriNotRunning_and_starts_nothing()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.SindriRunning = false;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.SindriNotRunning, state.Failure);
        Assert.DoesNotContain(SindriCommands.Start, f.Transport.Commands, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Starting_sindri_runs_the_start_command_then_connects_when_status_says_running()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.SindriRunning = false;
        _ = await f.Connect();

        var state = LinkFixture.Unwrap(await f.Link.StartSindri(LinkFixture.Ct));

        Assert.Equal(LinkPhase.Connected, state.Phase);
        Assert.Contains(SindriCommands.Start, f.Transport.Commands, StringComparer.Ordinal);
        _ = await f.Link.Disconnect(LinkFixture.Ct);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Starting_sindri_on_a_computer_without_it_ends_with_SindriNotInstalled()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.SindriInstalled = false;

        var state = LinkFixture.Unwrap(await f.Link.StartSindri(LinkFixture.Ct));

        Assert.Equal(LinkFailure.SindriNotInstalled, state.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Remote_access_that_is_off_ends_with_RemoteOff_and_opens_no_port()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.RemoteEnabled = false;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.RemoteOff, state.Failure);
        Assert.Equal(0, f.Transport.ForwardsOpened);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_status_with_no_install_id_ends_with_Other_and_sends_no_secret()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.NamesInstall = false;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.Other, state.Failure);
        Assert.Empty(f.Http.CodesSeen);
        Assert.Empty(f.Http.CredentialsSeen);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_port_that_forwards_to_something_that_is_not_sindri_ends_with_ComputerChanged()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.ServesSomethingElse = true;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.ComputerChanged, state.Failure);
        Assert.Empty(f.Http.CodesSeen);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_forward_that_nothing_answers_ends_with_Unreachable_after_twenty_seconds_of_polling()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Http.Up = false;

        var connecting = f.Connect();
        await f.Until(() => connecting.IsCompleted);
        var state = await connecting;

        Assert.Equal(LinkFailure.Unreachable, state.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_computer_that_refuses_port_forwards_ends_with_ForwardingRefused_and_nothing_stays_open()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.RefuseForward = true;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.ForwardingRefused, state.Failure);
        Assert.False(LinkRules.Retries(LinkFailure.ForwardingRefused));
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
    }
}
