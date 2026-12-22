using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Host.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.WorkflowResume;

/// <summary>Issue #5252: verifies WorkflowResumeRecoveryHost sweeps periodically while the host holds the lease.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowResumeRecoveryHostTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class CountingReconciler : IWorkflowResumeReconciler
    {
        private int _passes;

        public int Passes => Volatile.Read(ref _passes);

        public ValueTask<Result<WorkflowResumeReconcileSummary>> Reconcile(CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _passes);
            return ValueTask.FromResult<Result<WorkflowResumeReconcileSummary>>(new WorkflowResumeReconcileSummary(0, 0, 0, 0));
        }
    }

    [Fact]
    public async Task The_recovery_host_sweeps_periodically_while_holding_the_lease()
    {
        var harness = new SliceHarness();
        _ = await harness.HoldLease();
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var reconciler = new CountingReconciler();
        await using var provider = new ServiceCollection().AddSingleton<IWorkflowResumeReconciler>(reconciler).BuildServiceProvider();
        using var host = new WorkflowResumeRecoveryHost(provider.GetRequiredService<IServiceScopeFactory>(), harness.Held, clock, NullLogger<WorkflowResumeRecoveryHost>.Instance);

        await host.StartAsync(Token);
        for (var tries = 0; tries < 300 && reconciler.Passes < 3; tries++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, Token);
            clock.Advance(TimeSpan.FromSeconds(15));
        }

        await host.StopAsync(Token);
        Assert.True(reconciler.Passes >= 3, $"expected at least 3 reconcile passes, saw {reconciler.Passes.ToString(CultureInfo.InvariantCulture)}");
    }
}
