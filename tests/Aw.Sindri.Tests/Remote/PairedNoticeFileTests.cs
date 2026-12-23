using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.RemoteAccess;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Notifications;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Notifications;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>The notice a pairing leaves on the desk, through the real notices file: one line for the app and one banner that opens Needs you.</summary>
[Lane(TestLane.Integration)]
public sealed class PairedNoticeFileTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_pairing_leaves_a_line_and_a_banner_for_the_owner_without_the_code_or_the_credential()
    {
        using var home = new TempHome();
        var os = new FakeOsNotifier();
        using var file = new FileDeskNotices(new SindriSettings(home.Path, Path.Combine(home.Path, "profile.yaml")), os, SliceHarness.Json);
        var store = new FakePairedDeviceStore(new FakeTimeProvider(KnownInstants.Epoch));
        var listener = new FakeRemoteListener { Port = 7494, SshTarget = "owner@box" };
        var entropy = new SequentialRemoteEntropy();
        var owner = new FixedCallerContextAccessor(A.Caller().AtTerminal().Client(ClientLabel.Cli).Build());
        _ = await store.SetEnabled(enabled: true, "human:cli", Cancel);
        _ = await listener.Open(Cancel);
        var minted = (await new MintPairCodeService(store, entropy, listener, owner).Handle(new MintPairCodeRequest(), Cancel)).Value;

        var paired = (await new PairDeviceService(store, entropy, new PairedNotice(store, file)).Handle(new PairDeviceRequest(minted.Code, "phone"), Cancel)).Value;

        var line = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(home.Path, "notifications.jsonl"), Cancel));
        Assert.Contains("A device was paired with Sindri: 'phone'", line, StringComparison.Ordinal);
        Assert.Contains("sindri remote revoke " + paired.DeviceId.Value, line, StringComparison.Ordinal);
        Assert.Contains("let in by human:", line, StringComparison.Ordinal);
        Assert.DoesNotContain(minted.Code, line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(paired.Token, line, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", line, StringComparison.Ordinal);
        Assert.Equal("home/needs-you", Assert.Single(os.Links));
    }
}
