using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>The review readiness stores (issue 5222, PR 2 and position 08): decisions, policy, receipts, brief and proof sources, and the fallback proof reader stub.</summary>
internal static class ReadinessServiceCollectionExtensions
{
    // why: TryAdd, so a proof reader (position 08) or source registered earlier wins
    internal static IServiceCollection AddReadiness(this IServiceCollection services)
    {
        services.TryAddSingleton<Core.Reviews.Readiness.IReviewReceipts, Reviews.Readiness.FileReviewReceipts>();
        services.TryAddSingleton<Core.Reviews.Readiness.IProjectBriefSource, Reviews.Readiness.FileProjectBriefSource>();
        services.TryAddSingleton<Core.Reviews.Readiness.IProjectProofSource, Reviews.Readiness.FileProjectProofSource>();
        services.TryAddSingleton<Core.Reviews.Readiness.IProjectProofReader, Reviews.Readiness.UnavailableProjectProofReader>();
        return services
            .AddSingleton<Core.Reviews.Readiness.IReadinessDecisions, Reviews.Readiness.FileReadinessDecisions>()
            .AddSingleton<Core.Reviews.Readiness.IReadinessPolicySource, Reviews.Readiness.FileReadinessPolicySource>()
            .AddSingleton<Core.Reviews.Recheck.IRecheckSlots, Reviews.Recheck.FileRecheckSlots>();
    }
}
