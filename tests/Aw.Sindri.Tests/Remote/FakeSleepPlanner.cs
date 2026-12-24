using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Tests.Remote;

internal sealed class FakeSleepPlanner : ISleepPlanner
{
    public SleepPlan Answer { get; set; } = SleepPlan.KeptAwake;

    public bool Holding { get; set; } = true;

    public ValueTask<SleepPlan> Plan(CancellationToken cancellationToken) => ValueTask.FromResult(Answer);
}
