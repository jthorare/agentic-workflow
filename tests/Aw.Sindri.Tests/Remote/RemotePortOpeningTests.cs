using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.RemoteAccess;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.PhonePush;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// A port that is still opening has a code of its own (issue 6055), so a client that waits doesn't have to read words. A port that stays closed keeps its
/// reason and is never called opening.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RemotePortOpeningTests
{
    private const string Code = "SND-REMOTE-024";

    private readonly FakePairedDeviceStore _store = new(new FakeTimeProvider(KnownInstants.Epoch));
    private readonly FakeRemoteListener _listener = new() { Port = 7494 };
    private readonly RemoteConnections _connections = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static FixedCallerContextAccessor Owner => new(A.Caller().AtTerminal().Client(ClientLabel.Cli).Build());

    private RemoteStatusReader Reader => new(_store, _listener, new SetupSources.FixedBuildStamps(), _connections, new RemoteWrongCodes(), new FakeSleepPlanner());

    private MintPairCodeService Mint => new(_store, new SequentialRemoteEntropy(), _listener, Owner);

    [Fact]
    public async Task An_opening_port_is_named_by_its_code_and_gives_no_reason()
    {
        var status = (await Reader.Read(Cancel)).Value;

        Assert.Equal((true, false, null, Code), (status.Enabled, status.Listening, status.ClosedReason, status.ClosedCode));
    }

    [Fact]
    public async Task An_open_port_has_no_code()
    {
        _ = await _listener.Open(Cancel);

        var status = (await Reader.Read(Cancel)).Value;

        Assert.Equal((true, null, null), (status.Listening, status.ClosedReason, status.ClosedCode));
    }

    [Fact]
    public async Task A_port_that_stays_closed_keeps_its_reason_and_is_not_called_opening()
    {
        _listener.FailsToOpen = "another program holds 127.0.0.1:7494";
        _ = await _listener.Open(Cancel);
        _listener.Opening = true;   // a retry runs: the last reason still holds

        var status = (await Reader.Read(Cancel)).Value;

        Assert.Equal((false, "another program holds 127.0.0.1:7494", null), (status.Listening, status.ClosedReason, status.ClosedCode));
    }

    [Fact]
    public async Task A_start_that_ends_without_opening_leaves_no_opening_port()
    {
        _ = await _store.SetEnabled(enabled: false, "human:cli", Cancel);
        using var access = new RemoteSwitch(_store, _listener, _connections, new FakePhoneSends());

        _ = await access.Start(Cancel);

        Assert.False(_listener.Opening);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_start_that_cannot_read_the_record_leaves_the_port_as_it_is_and_not_opening(bool alreadyOpen)
    {
        if (alreadyOpen)
        {
            _ = await _listener.Open(Cancel);   // an 'on' that had its turn just before the start
        }

        _store.FailsToReadState = SindriErrors.RemoteOff.With("the ledger is locked");
        using var access = new RemoteSwitch(_store, _listener, _connections, new FakePhoneSends());

        var started = await access.Start(Cancel);

        Assert.Equal((true, alreadyOpen, false), (started.IsError, _listener.Listening, _listener.Opening));
    }

    [Fact]
    public async Task The_refusal_to_pair_while_opening_has_the_code_and_a_code_is_made_right_after()
    {
        var early = await Mint.Handle(new MintPairCodeRequest(), Cancel);
        _ = await _listener.Open(Cancel);
        var later = await Mint.Handle(new MintPairCodeRequest(), Cancel);

        Assert.Equal(Code, early.Error.Code);
        Assert.Contains("still opening", early.Error.Message, StringComparison.Ordinal);
        Assert.True(later.IsSuccess);
    }

    [Fact]
    public async Task The_refusal_to_pair_for_a_port_that_stays_closed_is_the_old_one()
    {
        _listener.FailsToOpen = "another program holds 127.0.0.1:7494";
        _ = await _listener.Open(Cancel);

        var refused = await Mint.Handle(new MintPairCodeRequest(), Cancel);

        Assert.Equal((SindriErrors.RemoteOff.Code, "another program holds 127.0.0.1:7494"), (refused.Error.Code, refused.Error.Message));
    }

    [Fact]
    public async Task A_closed_port_with_no_reason_is_not_called_opening()
    {
        _ = await _listener.Close(Cancel);

        var status = (await Reader.Read(Cancel)).Value;
        var refused = await Mint.Handle(new MintPairCodeRequest(), Cancel);

        Assert.Null(status.ClosedCode);
        Assert.Equal(SindriErrors.RemoteOff.Code, refused.Error.Code);
        Assert.DoesNotContain("opening", refused.Error.Message, StringComparison.Ordinal);
    }
}
