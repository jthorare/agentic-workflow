using Aw.Redaction;
using Aw.Workshop.Core;
using Aw.Workshop.Infrastructure;
using Aw.Workshop.Infrastructure.Registration;

namespace Aw.Workshop.Tests;

public sealed class WorkshopPortGuardTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task A_persistent_non_loopback_listener_ends_the_run_after_a_second_look()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        stop.CancelAfter(TimeSpan.FromSeconds(5));
        using var step = new WorkshopLiveStep(new WorkshopStep("web", WorkshopStepKind.Server, ["web"]), 7450);
        var parts = new WorkshopRunParts(new WorkshopRunRecords("unused"), WorkshopInfrastructureServiceCollectionExtensions.Processes(),
            new WorkshopPortPool(), Redactor.Default, WorkshopLimits.Default with { Watch = TimeSpan.FromMilliseconds(1) },
            TimeProvider.System, new Dictionary<string, string>(StringComparer.Ordinal));
        var checks = 0;
        string? failure = null;
        var watch = WorkshopPortGuard.Watch([step], Look, Fail, parts, stop.Token);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watch);
        Assert.Equal(2, checks);
        Assert.Equal("non-loopback listener", failure);

        WorkshopPortView Look(WorkshopLiveStep observed)
        {
            Assert.Same(step, observed);
            checks++;
            return new WorkshopPortView(Address: null, Problem: "non-loopback listener");
        }

        void Fail(WorkshopLiveStep failed, string reason)
        {
            Assert.Same(step, failed);
            failure = reason;
            stop.Cancel();
        }
    }
}
