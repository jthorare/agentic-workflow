using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>The review readiness stores (issue 5222, PR 2): the decision record, the policy file and the two producer stubs.</summary>
internal static class ReadinessServiceCollectionExtensions
{
    // why: TryAdd for the two stubs, so a real receipt store (position 03) or proof reader (position 08) registered anywhere wins
    internal static IServiceCollection AddReadiness(this IServiceCollection services)
    {
        services.TryAddSingleton<Core.Reviews.Readiness.IReviewReceipts, Reviews.Readiness.UnavailableReviewReceipts>();
        services.TryAddSingleton<Core.Reviews.Readiness.IProjectProofReader, Reviews.Readiness.UnavailableProjectProofReader>();
        return services
            .AddSingleton<Core.Reviews.Readiness.IReadinessDecisions, Reviews.Readiness.FileReadinessDecisions>()
            .AddSingleton<Core.Reviews.Readiness.IReadinessPolicySource, Reviews.Readiness.FileReadinessPolicySource>()
            .AddSingleton<Core.Reviews.Recheck.IRecheckSlots, Reviews.Recheck.FileRecheckSlots>();
    }
}
