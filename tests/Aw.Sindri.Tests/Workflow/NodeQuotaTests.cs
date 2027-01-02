using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Boards;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>The share of a provider's allotment a launch goes by: a window that started over is all there again, and a figure nobody can read stays unknown.</summary>
[Lane(TestLane.Unit)]
public sealed class NodeQuotaTests
{
    private static readonly DateTimeOffset _now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly UsageWindow _startedOver = new("weekly", UsedPct: null, _now);

    [Fact]
    public async Task A_provider_whose_only_window_started_over_has_its_whole_allotment() =>
        Assert.Equal(0, await Used(UsageLimitState.Ok, _startedOver));

    [Fact]
    public async Task An_open_window_decides_beside_one_that_started_over() =>
        Assert.Equal(0.4, await Used(UsageLimitState.Ok, _startedOver, new("5h", 40, _now.AddHours(1))));

    [Fact]
    public async Task An_open_window_without_a_share_stays_unknown() =>
        Assert.Null(await Used(UsageLimitState.Ok, _startedOver, new("5h", UsedPct: null, _now.AddHours(1))));

    [Theory]
    [InlineData(UsageLimitState.Missing)]
    [InlineData(UsageLimitState.Unreadable)]
    public async Task No_figure_stays_unknown(UsageLimitState state) => Assert.Null(await Used(state));

    private static async Task<double?> Used(UsageLimitState state, params UsageWindow[] windows)
    {
        var quota = new NodeQuota([new FakeUsageLimitReader("codex", windows) { State = state }], new NoSession(), new FakeTimeProvider(_now));
        var limit = quota.Read(AgentId.From("codex"));
        Assert.NotNull(limit);
        return (await quota.Sample(A.LaunchRequest().Build(), limit, TestContext.Current.CancellationToken)).Used;
    }

    private sealed class NoSession : ILaunchUsage
    {
        public ValueTask<IReadOnlyList<ModelTokens>?> OfSession(AgentId target, SessionId session, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<ModelTokens>?>(null);
    }
}
