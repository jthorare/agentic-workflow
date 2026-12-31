using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Tests.Workflow;

[Lane(TestLane.Unit)]
public sealed class ModelPickerPrecedenceTests
{
    private static readonly IReadOnlyList<RankedModel> _models = ModelBands.Rank(
    [
        new ModelFacts("haiku", "Haiku", ModelSource.Discovered),
        new ModelFacts("sonnet", "Sonnet", ModelSource.Discovered),
        new ModelFacts("opus", "Opus", ModelSource.Discovered),
    ]);

    [Theory]
    [InlineData(0.79, 0, "sonnet", "sonnet")]
    [InlineData(0.80, 49_999, "sonnet", "haiku")]
    [InlineData(0.80, 50_000, "sonnet", "opus")]
    [InlineData(0.70, 50_000, "haiku", "opus")]
    public void Warm_cache_precedes_soft_cap_then_preference(double used, long cached, string preference, string expected)
    {
        var decision = new NodeUsage(used, "opus", cached).Choose(_models, ModelTier.None, preference);
        Assert.Equal(expected, decision.Value);
    }

    [Fact]
    public void Strong_work_never_falls_below_the_floor()
    {
        var floor = RiskFloors.FloorOf("terraform apply");
        var allowed = ModelCandidates.For(_models, new ModelConstraints(floor)).Candidates;
        var pick = new NodeUsage(0.9, "haiku", 60_000).Choose(allowed, floor, "opus");
        Assert.Equal("opus", pick.Value);
    }

    [Theory]
    [InlineData(null, "SND-QUOTA-002")]
    [InlineData(1.0, "SND-QUOTA-001")]
    public void Unknown_or_exhausted_quota_cannot_start_a_paid_turn(double? used, string code)
    {
        var decision = new NodeUsage(used, "opus", 60_000).Choose(_models, ModelTier.Strong, "opus");
        Assert.Equal(code, decision.Error.Code);
    }
}
