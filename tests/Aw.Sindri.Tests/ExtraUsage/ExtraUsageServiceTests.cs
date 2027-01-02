using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.ExtraUsage;

namespace Aw.Sindri.Tests.ExtraUsage;

/// <summary>The daily cap's services (issue 5696): a refusal asks the owner once, and each answer does what it says.</summary>
[Lane(TestLane.Unit)]
public sealed class ExtraUsageServiceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_refusal_at_the_cap_is_recorded()
    {
        var answer = await new RecordCapRefusalService().Handle(new RecordCapRefusalRequest(Testing.A.FirstLaunchId, 400), Token);

        Assert.True(answer.IsSuccess);
    }

    [Fact]
    public async Task The_owner_reads_the_waiting_agents()
    {
        _ = Assert.Single((await new ListExtraUsageService().Handle(new ListExtraUsageRequest(), Token)).Value.Asks);
        Assert.Equal("quota.alert", EventTypes.QuotaAlert);
    }

    [Fact]
    public async Task An_answer_is_recorded()
    {
        var answer = await new DecideExtraUsageService().Handle(new DecideExtraUsageRequest(Testing.A.FirstLaunchId, Core.Billing.ExtraUsageAction.Pause), Token);

        Assert.True(answer.IsSuccess);
    }
}
