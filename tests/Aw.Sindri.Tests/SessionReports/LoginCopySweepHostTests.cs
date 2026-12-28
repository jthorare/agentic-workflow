using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>The running Sindri sweeps the sign-in copies (#6231): from its first pass on, so a crash's copies go at the next start.</summary>
[Lane(TestLane.Unit)]
public sealed class LoginCopySweepHostTests
{
    [Fact]
    public async Task The_first_pass_after_a_start_sweeps_the_sign_in_copies()
    {
        var sweep = new CountingSweep();
        var clock = new FakeTimeProvider();
        var harness = new SessionHarness();
        await using var services = new ServiceCollection()
            .AddSingleton<ILoginCopySweep>(sweep)
            .AddSingleton(harness.Revival())
            .AddSingleton<IViewReader>(harness.Views.Views)
            .AddSingleton<IWaitingSteps, NoWaitingSteps>()
            .AddSingleton<ILostSessions, NoLostSessions>()
            .AddSingleton<IIdleSessions, NoIdleSessions>()
            .BuildServiceProvider();
        using var host = new LostSessionsHost(services.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<LostSessionsHost>.Instance);

        await host.StartAsync(TestContext.Current.CancellationToken);
        for (var pass = 0; pass < 500 && !sweep.Swept.IsCompleted; pass++)
        {
            clock.Advance(TimeSpan.FromSeconds(10));
            _ = await Task.WhenAny(sweep.Swept, Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, TestContext.Current.CancellationToken));
        }

        await host.StopAsync(TestContext.Current.CancellationToken);
        Assert.True(sweep.Swept.IsCompletedSuccessfully);
    }

    private sealed class CountingSweep : ILoginCopySweep
    {
        private readonly TaskCompletionSource _swept = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Swept => _swept.Task;

        public ValueTask<int> Sweep(CancellationToken cancellationToken)
        {
            _ = _swept.TrySetResult();
            return ValueTask.FromResult(0);
        }
    }

    private sealed class NoLostSessions : ILostSessions
    {
        public ValueTask<int> Sweep(CancellationToken cancellationToken) => ValueTask.FromResult(0);

        public ValueTask<int?> SweepFiles(TimeSpan olderThan, CancellationToken cancellationToken) => ValueTask.FromResult<int?>(0);
    }

    private sealed class NoWaitingSteps : IWaitingSteps
    {
        public ValueTask<int> Sweep(CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }

    private sealed class NoIdleSessions : IIdleSessions
    {
        public ValueTask<int> Sweep(CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
}
