using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Tests.Remote;

internal sealed class FakeSleepPlanner : ISleepPlanner
{
    public SleepPlan Answer { get; set; } = SleepPlan.KeptAwake;

    public ValueTask<SleepPlan> Plan(CancellationToken cancellationToken) => ValueTask.FromResult(Answer);
}
