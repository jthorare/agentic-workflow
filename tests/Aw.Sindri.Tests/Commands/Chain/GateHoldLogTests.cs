using Aw.Sindri.Core.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands.Chain;

/// <summary>A command that held the command gate for over 5 s is named in the log (issue 5975): every command that waited for it that long got SND-API-009, and serve.log did not say which command it was.</summary>
public sealed class GateHoldLogTests : IAsyncDisposable
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private readonly ChainHarness _c = new();

    public ValueTask DisposeAsync() => _c.DisposeAsync();

    private static CallerContext Human => A.Caller().AtTerminal().Client(ClientLabel.Cli).Build();

    [Fact, Trait("Lane", "unit")]
    public async Task A_hold_over_5_seconds_is_logged_with_the_command_name()
    {
        _ = await _c.H.HoldLease();
        var held = _c.Start(new FixtureCommand("block"), Human);
        await _c.Latch.Entered.Task.WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        _c.H.Clock.Advance(TimeSpan.FromSeconds(6));
        _c.Latch.Release.SetResult();
        _ = await held.WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Contains("FixtureCommand held the command gate for 6 s", Assert.Single(_c.GateLog.Lines), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_short_hold_is_not_logged()
    {
        _ = await _c.H.HoldLease();

        var accepted = await _c.Run<FixtureCommand, CommandAccepted>(new FixtureCommand("accept"), Human);

        Assert.True(accepted.IsSuccess);
        Assert.Empty(_c.GateLog.Lines);
    }
}
