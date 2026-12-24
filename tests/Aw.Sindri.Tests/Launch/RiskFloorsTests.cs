using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The risk floors, the cache-read weight and the prompt-cache switch guard (#5511 PR 5): three pure rules.</summary>
[Lane(TestLane.Unit)]
public sealed class RiskFloorsTests
{
    [Theory]
    [InlineData("Run terraform plan in infra/", "iac:terraform")]
    [InlineData("edit modules/vpc/main.tf", "iac:terraform")]
    [InlineData("DROP TABLE orders in prod", "prod:destroy")]
    [InlineData("then rm -rf /var/lib/prod-data", "prod:destroy")]
    [InlineData("Rotate the JWT signing key", "security:auth")]
    [InlineData("tighten the IAM policy", "security:auth")]
    [InlineData("Destroy the production database", "prod:destroy")]
    [InlineData("Drop the users table", "prod:destroy")]
    [InlineData("Tear down prod", "prod:destroy")]
    [InlineData("kubectl delete namespace payments", "prod:destroy")]
    [InlineData("Rotate the secrets", "security:auth")]
    [InlineData("Add RBAC to the admin routes", "security:auth")]
    public void A_brief_that_names_a_risk_is_tagged(string brief, string tag)
    {
        Assert.Contains(RiskFloors.TagsOf(brief), t => string.Equals(t, tag, StringComparison.Ordinal));
        Assert.Equal(ModelTier.Strong, RiskFloors.FloorOf(brief));
    }

    [Theory]
    [InlineData("Fix the flaky test")]
    [InlineData("Credit the author in the changelog")]
    [InlineData("Rename the authorize button label")]
    [InlineData("then rm -rf the build dir")]
    [InlineData("no secrets in the logs")]
    [InlineData("then rm -rf /tmp/build")]
    [InlineData("Restyle the password field label")]
    [InlineData("")]
    [InlineData(null)]
    public void An_ordinary_brief_has_no_floor(string? brief)
    {
        Assert.Empty(RiskFloors.TagsOf(brief));
        Assert.Equal(ModelTier.None, RiskFloors.FloorOf(brief));
    }

    [Fact]
    public void Cache_reads_count_at_a_tenth_and_a_sample_without_them_counts_whole()
    {
        Assert.Equal(35_000L, CacheReadWeight.Weighted(inputTokens: 210_000, outputTokens: 5_000, cacheReadTokens: 200_000));
        Assert.Equal(1_100L, CacheReadWeight.Weighted(1_000, 100, cacheReadTokens: null));
        Assert.Equal(10L, CacheReadWeight.Weighted(inputTokens: 100, outputTokens: 0, cacheReadTokens: 100));
        Assert.Equal(1L, CacheReadWeight.Weighted(inputTokens: 5, outputTokens: 0, cacheReadTokens: 5));   // a partial token rounds up
    }

    [Fact]
    public void A_cache_read_larger_than_the_input_is_clamped_to_the_input() =>
        Assert.Equal(CacheReadWeight.Weighted(100, 0, 100), CacheReadWeight.Weighted(100, 0, 9_999));

    [Theory]
    [InlineData(226_000L, 5, 2, true)]    // a downgrade over a warm prefix is held
    [InlineData(49_999L, 5, 2, false)]    // under the line it goes through
    [InlineData(226_000L, 2, 5, false)]   // a move up is never held
    [InlineData(226_000L, 3, 3, false)]   // same model
    public void The_guard_holds_only_a_downgrade_over_a_warm_prefix(long cached, int current, int candidate, bool held) =>
        Assert.Equal(held, PromptCacheSwitchGuard.Holds(cached, current, candidate));
}
