using Aw.Kernel.Services;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.GetHomeRank;
using Aw.Sindri.Features.GetHomeRow;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Features.HomeLanes;
using Aw.Sindri.Features.HomeRuns;
using Aw.Sindri.Features.ListHome;
using Aw.Sindri.Features.ListHomeDone;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the Home slices (home spec §8): the four reads behind the query chain, the act on a decision, and the collectors that raise and clear rows (E1).</summary>
internal static class HomeServiceCollectionExtensions
{
    /// <summary>Adds ListHome, GetHomeRow, ListHomeDone, GetHomeRank, the built-in collectors and the source board they report to.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddHomeSlices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IValidator<ListHomeRequest>, AcceptAllValidator<ListHomeRequest>>().AddQuery<ListHomeRequest, ListHomeResponse, ListHomeService>()
            .AddScoped<IValidator<GetHomeRowRequest>, AcceptAllValidator<GetHomeRowRequest>>()
            .AddQuery<GetHomeRowRequest, GetHomeRowResponse, GetHomeRowService>()
            .AddScoped<IValidator<ListHomeDoneRequest>, AcceptAllValidator<ListHomeDoneRequest>>()
            .AddQuery<ListHomeDoneRequest, ListHomeDoneResponse, ListHomeDoneService>()
            .AddScoped<IValidator<ListUsageLimits.ListUsageLimitsRequest>, AcceptAllValidator<ListUsageLimits.ListUsageLimitsRequest>>()
            .AddQuery<ListUsageLimits.ListUsageLimitsRequest, ListUsageLimits.ListUsageLimitsResponse, ListUsageLimits.ListUsageLimitsService>()
            .AddScoped<IValidator<GetHomeRankRequest>, AcceptAllValidator<GetHomeRankRequest>>()
            .AddQuery<GetHomeRankRequest, GetHomeRankResponse, GetHomeRankService>()
            .AddScoped<HomeRowWriter>()
            .AddScoped<HomeDecisionWriter>()
            .AddScoped<DecisionAsks>().AddScoped<IHomeAskReader>(static sp => sp.GetRequiredService<DecisionAsks>()).AddScoped<DecisionMarks>()
            // a decision settled from Home (issue 5251)
            .AddScoped<MetaQuestionWriteBack>()
            .AddScoped<IValidator<ActOnDecisionRequest>, AcceptAllValidator<ActOnDecisionRequest>>()
            .AddCommand<ActOnDecisionRequest, ActOnDecisionResponse, ActOnDecisionService>()
            .AddScoped<IScheduledService, HomeRunsService>().AddSingleton(HomeRunsService.BuiltIn)   // 'home-runs' (E1): failed runs the owner has not seen
                                                                                                     // 'home-lanes' (E1): lanes, limits and the merge queue from aw-meta
            .AddScoped<IScheduledService, HomeLanesService>().AddSingleton(HomeLanesService.BuiltIn)
            .AddSingleton(static sp => SourceBoard(sp.GetRequiredService<TimeProvider>()))
            // the decision sources, in the order their words win (issue 5250)
            .AddScoped<IHomeDecisionSource, WorkflowQuestionSource>()
            .AddScoped<IHomeDecisionSource, SkillSessionSource>()
            .AddScoped<IHomeDecisionSource, ReviewWaitSource>()
            .AddScoped<IHomeDecisionSource, MetaOwnerQueueSource>()
            // 'home-decisions' (issue 5250): one row per decision across its surfaces
            .AddScoped<IScheduledService, HomeDecisionsService>().AddSingleton(HomeDecisionsService.BuiltIn);
    }

    // Every source Home reads is named up front, so a source that has not been read yet shows as such and an empty Home never claims more than was read.
    private static HomeSourceBoard SourceBoard(TimeProvider clock)
    {
        var board = new HomeSourceBoard(clock);
        foreach (var name in (string[])[HomeRunRows.SourceName, HomeLaneRows.SourceName, WorkflowQuestionSource.SourceName, SkillSessionSource.SourceName,
            ReviewWaitSource.SourceName, MetaOwnerQueueSource.SourceName])
        {
            board.Expect(name);
        }

        return board;
    }
}
