using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>Each accepted import creates a distinct mission, even for an identical plan.</summary>
public abstract class MissionStoreContract
{
    /// <summary>Creates the store under test.</summary>
    /// <returns>An empty store.</returns>
    protected abstract IMissionStore Create();

    [Fact]
    public async Task Adding_the_same_plan_twice_returns_distinct_ids()
    {
        var store = Create();
        var cancellation = TestContext.Current.CancellationToken;
        var stage = new PlanStage(StageId.From("S1"), [], "# Stage 1", "me");
        var plan = new MissionPlan("First stage", [stage], "{}", "hash", "{}");

        var first = await store.Add("owner/repo", plan, cancellation);
        var second = await store.Add("owner/repo", plan, cancellation);

        Expect.True(first.IsSuccess);
        Expect.True(second.IsSuccess);
        Expect.True(first.Value != second.Value);
    }
}
