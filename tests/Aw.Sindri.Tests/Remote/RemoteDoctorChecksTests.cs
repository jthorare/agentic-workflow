using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The 'remote' rows of 'sindri doctor' (REQ-15): off, on and answering, on but closed, and on macOS whether serve comes back at login.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteDoctorChecksTests
{
    private static readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakePairedDeviceStore _store = new(_clock);

    private readonly FakeSleepPlanner _sleep = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RemoteDoctorChecks Checks(bool answers, string? daemon = null) => new(_store, 7494, (_, _) => ValueTask.FromResult(answers), daemon, _clock, _sleep);

    [Theory]
    [InlineData(SleepPlan.SwitchedOff, CheckState.Ok)]
    [InlineData(SleepPlan.OnBattery, CheckState.Ok)]
    [InlineData(SleepPlan.NoTool, CheckState.Warn)]
    public async Task A_computer_that_may_sleep_gets_its_own_row(object plan, CheckState state)
    {
        _sleep.Answer = (SleepPlan)plan;

        var row = Assert.Single(await Checks(answers: true).Run(Ct), static r => r.Name == "remote:sleep");

        Assert.Equal(state, row.State);
        Assert.Contains("sleep", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Off_is_one_ok_row_and_the_port_is_not_probed()
    {
        var probed = false;
        var checks = new RemoteDoctorChecks(_store, 7494, (_, _) =>
        {
            probed = true;
            return ValueTask.FromResult(true);
        }, daemon: "/nowhere/dev.sindri.serve.plist", _clock, _sleep);

        _ = await _store.SetEnabled(enabled: false, "human:cli", Ct);

        var row = Assert.Single(await checks.Run(Ct));

        Assert.Equal(("remote", CheckState.Ok, "remote access is off: someone ran 'sindri remote off' here (turn it on: sindri remote on)"), (row.Name, row.State, row.Detail));
        Assert.False(probed);
    }

    [Fact]
    public async Task On_and_answering_counts_the_devices_that_are_not_revoked()
    {
        _ = await _store.SetEnabled(enabled: true, "human:cli", Ct);
        _ = await _store.Mint("code-1", RemoteSecrets.CodeLife, "human:cli", Ct);
        _ = await _store.Pair("code-1", "hash-1", "phone", Ct);
        _ = await _store.Mint("code-2", RemoteSecrets.CodeLife, "human:cli", Ct);
        var gone = (await _store.Pair("code-2", "hash-2", "laptop", Ct)).Value.Device ?? throw new InvalidOperationException("the code didn't pair");
        _ = await _store.Revoke(gone.Id, "human:cli", Ct);

        var row = Assert.Single(await Checks(answers: true).Run(Ct));

        Assert.Equal(("remote", CheckState.Ok, "remote access is on: 127.0.0.1:7494 answers, 1 paired device(s)"), (row.Name, row.State, row.Detail));
    }

    [Fact]
    public async Task A_device_whose_thirty_days_ran_out_is_not_counted()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var store = new FakePairedDeviceStore(clock);
        _ = await store.Mint("code-1", RemoteSecrets.CodeLife, "human:cli", Ct);
        _ = await store.Pair("code-1", "hash-1", "phone", Ct);
        clock.Advance(RemoteSecrets.DeviceIdle);
        var checks = new RemoteDoctorChecks(store, 7494, (_, _) => ValueTask.FromResult(true), daemon: null, clock, _sleep);

        var row = Assert.Single(await checks.Run(Ct));

        Assert.Contains("0 paired device(s)", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fresh_home_is_on_and_a_closed_port_warns_with_the_fix()
    {

        var row = Assert.Single(await Checks(answers: false).Run(Ct));

        Assert.Equal(("remote", CheckState.Warn, "remote access is on, but 127.0.0.1:7494 doesn't answer as Sindri: serve isn't running, or another program holds the port"), (row.Name, row.State, row.Detail));
        Assert.Contains("sindri remote status says why", row.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_macos_a_missing_launch_agent_is_fine_because_the_login_daemon_is_optional()
    {
        _ = await _store.SetEnabled(enabled: true, "human:cli", Ct);

        var rows = await Checks(answers: true, daemon: "/nowhere/dev.sindri.serve.plist").Run(Ct);

        Assert.Equal(2, rows.Count);
        Assert.Equal(("remote:daemon", CheckState.Ok, null), (rows[1].Name, rows[1].State, rows[1].Fix));
        Assert.Contains("optional: sindri serve install-daemon", rows[1].Detail, StringComparison.Ordinal);
    }
}
