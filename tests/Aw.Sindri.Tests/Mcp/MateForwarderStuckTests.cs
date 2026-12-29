using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Listeners;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>A forwarder whose listener is stuck in work no token can end (issue 7149) says so at its limit, and the next start gets a listener.</summary>
public sealed class MateForwarderStuckTests(PlainMcpHost plain) : IClassFixture<PlainMcpHost>
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task A_stuck_listener_ends_with_a_reason_and_does_not_block_the_next_start()
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new FakeTimeProvider();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var late = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var built = 0;
        await using var forwarder = new MateForwarderService(plain.Host.App.Services, plain.Host.App.Services.GetRequiredService<IMateLaunch>(), time, NullLogger<MateForwarderService>.Instance)
        {
            NewBuilder = () =>
            {
                if (Interlocked.Increment(ref built) == 1)
                {
                    _ = entered.TrySetResult();
                    release.Wait(CancellationToken.None);
                    _ = late.TrySetResult();
                }

                return LoopbackBuilder.Create();
            },
        };
        try
        {
            var first = forwarder.EnsureStarted(ct).AsTask();
            await entered.Task.WaitAsync(_patience, RealTime.Clock, ct);
            time.Advance(MateForwarderService.StartLimit);
            var stuck = await first.WaitAsync(_patience, RealTime.Clock, ct);

            var next = await forwarder.EnsureStarted(ct).AsTask().WaitAsync(_patience, RealTime.Clock, ct);

            Assert.Equal("SND-MATE-003", stuck.Error.Code);
            Assert.Contains("20 s", stuck.Error.Message, StringComparison.Ordinal);
            Assert.False(next.IsError);
            Assert.Equal(next.Value, forwarder.Port);
        }
        finally
        {
            release.Set();
            await late.Task.WaitAsync(_patience, RealTime.Clock, ct);
        }
    }
}
