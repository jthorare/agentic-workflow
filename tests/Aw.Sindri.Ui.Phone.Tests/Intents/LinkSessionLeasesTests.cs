using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

/// <summary>Regression tests for <see cref="LinkSession"/> intent lease draining across Disconnect, TakeOver, re-selection, and RemoveKey.</summary>
[Trait("Lane", "unit")]
public sealed class LinkSessionLeasesTests
{
    [Fact]
    public void LinkSession_Disconnect_drains_active_intent_lease_and_rejects_new_leases_while_draining() => UiPump.Run(async () =>
    {
        var rig = await PairedRigAsync(PhoneRig.Studio);
        var session = new LinkSession(rig.Ports());
        session.Pick(PhoneRig.Studio);
        await session.Connect();

        var lease = session.TryAcquireIntentLease(PhoneRig.Studio.Id.Value);
        Assert.NotNull(lease);
        Assert.Null(session.TryAcquireIntentLease("   "));
        Assert.Equal(1, session.ActiveLeaseCount(PhoneRig.Studio.Id));

        var disconnectTask = session.Disconnect(PhoneRig.Studio.Id);
        await Task.Yield();
        Assert.False(disconnectTask.IsCompleted);
        Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Studio.Id).Phase);
        Assert.Null(session.TryAcquireIntentLease(PhoneRig.Studio.Id));

        lease.Dispose();
        await disconnectTask;
        Assert.Equal(LinkPhase.Idle, session.StateOf(PhoneRig.Studio.Id).Phase);
        Assert.Equal(0, session.ActiveLeaseCount(PhoneRig.Studio.Id));
    });

    [Fact]
    public void LinkSession_TakeOver_drains_previous_computer_lease_before_disconnecting_it() => UiPump.Run(async () =>
    {
        var rig = await PairedRigAsync(PhoneRig.Studio, PhoneRig.Work);
        var session = new LinkSession(rig.Ports());
        session.Pick(PhoneRig.Studio);
        await session.Connect();

        var studioLease = session.TryAcquireIntentLease(PhoneRig.Studio.Id);
        Assert.NotNull(studioLease);
        session.Pick(PhoneRig.Work);
        await session.Connect();
        await Task.Yield();

        Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Work.Id).Phase);
        Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Studio.Id).Phase);
        Assert.Null(session.TryAcquireIntentLease(PhoneRig.Studio.Id));

        studioLease.Dispose();
        await rig.Until(() => session.StateOf(PhoneRig.Studio.Id).Phase == LinkPhase.Idle);
        Assert.Equal(LinkPhase.Idle, session.StateOf(PhoneRig.Studio.Id).Phase);
        Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Work.Id).Phase);
    });

    [Fact]
    public void LinkSession_stale_TakeOver_close_does_not_disconnect_reselected_active_computer() => UiPump.Run(async () =>
    {
        var rig = await PairedRigAsync(PhoneRig.Studio, PhoneRig.Work);
        var session = new LinkSession(rig.Ports());
        session.Pick(PhoneRig.Studio);
        await session.Connect();

        var studioLease = session.TryAcquireIntentLease(PhoneRig.Studio.Id);
        Assert.NotNull(studioLease);
        session.Pick(PhoneRig.Work);
        await session.Connect();
        await Task.Yield();

        session.Pick(PhoneRig.Studio);
        await session.Connect();
        studioLease.Dispose();
        await rig.Until(() =>
        {
            using var probe = session.TryAcquireIntentLease(PhoneRig.Studio.Id);
            return probe is not null;
        });

        Assert.Equal(PhoneRig.Studio.Id, session.Current?.Id);
        Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Studio.Id).Phase);
    });

    [Fact]
    public void LinkSession_RemoveKey_completes_after_active_intent_lease_drains() => UiPump.Run(async () =>
    {
        var rig = await PairedRigAsync(PhoneRig.Studio);
        var session = new LinkSession(rig.Ports());
        session.Pick(PhoneRig.Studio);
        await session.Connect();

        var lease = session.TryAcquireIntentLease(PhoneRig.Studio.Id);
        Assert.NotNull(lease);
        var removeTask = session.RemoveKey(PhoneRig.Studio);
        await Task.Yield();
        Assert.False(removeTask.IsCompleted);

        lease.Dispose();
        var why = await removeTask;
        Assert.Null(why);
        Assert.DoesNotContain("sindri-phone:studio", rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    [Fact]
    public void LinkSession_newer_RemoveKey_succeeds_when_overlapping_earlier_RemoveKey_on_active_lease() => UiPump.Run(async () =>
    {
        var rig = await PairedRigAsync(PhoneRig.Studio);
        var session = new LinkSession(rig.Ports());
        session.Pick(PhoneRig.Studio);
        await session.Connect();

        var lease = session.TryAcquireIntentLease(PhoneRig.Studio.Id);
        Assert.NotNull(lease);
        var first = session.RemoveKey(PhoneRig.Studio);
        await Task.Yield();
        var second = session.RemoveKey(PhoneRig.Studio);
        await Task.Yield();

        lease.Dispose();
        Assert.NotNull(await first);
        Assert.Null(await second);
        Assert.DoesNotContain("sindri-phone:studio", rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    [Fact]
    public void LinkSession_draining_StopAll_marks_later_RemoveKey_as_stopped_instead_of_reporting_gone() => UiPump.Run(async () =>
    {
        var rig = await PairedRigAsync(PhoneRig.Studio);
        var session = new LinkSession(rig.Ports());
        session.Pick(PhoneRig.Studio);
        await session.Connect();

        var lease = session.TryAcquireIntentLease(PhoneRig.Studio.Id);
        Assert.NotNull(lease);
        var stopAllTask = session.StopAll();
        await Task.Yield();
        Assert.False(stopAllTask.IsCompleted);

        rig.Gate.PauseAt(FakeStep.Open, once: true);
        var removeTask = session.RemoveKey(PhoneRig.Studio);
        await Task.Yield();
        lease.Dispose();
        await stopAllTask;
        rig.Gate.Release(FakeStep.Open);

        Assert.NotNull(await removeTask);
    });

    private static async Task<PhoneRig> PairedRigAsync(params Computer[] computers)
    {
        var saved = computers.Select(static c => new SavedComputer(c, HasKey: true, LastConnected: KnownInstants.Epoch)).ToArray();
        var rig = new PhoneRig(saved) { KeepTrying = false };
        foreach (var computer in computers)
        {
            await rig.Paired(computer);
        }

        return rig;
    }
}
