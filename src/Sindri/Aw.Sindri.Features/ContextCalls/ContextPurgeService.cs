using Aw.Context.Core.Engine;
using Aw.Context.Core.Eval.MapQuality;
using Aw.Context.Core.Facade;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.ContextCalls;

/// <summary>
/// The 'context-purge' background service (context spec §6.1, §9.1), every day without a profile entry (#7277): drops map exports past 14 days, the map
/// versions the retention rule names, and eval reports and the as-of map cache past 90 days.
/// </summary>
internal sealed class ContextPurgeService(IContextEngine engine) : IScheduledService
{
    internal static ServiceName ServiceId { get; } = ServiceName.From("context-purge");

    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Deletes old map versions, map exports and eval reports.";

    /// <summary>Runs without a profile entry, every 24 hours.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromHours(24)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var purged = await engine.PurgeExpired(cancellationToken).ConfigureAwait(false);
        if (purged.IsError)
        {
            return purged.Error;
        }

        var scope = new ContextScope(Settings: null, [], new ContextCaller(ContextCallerKind.Service, Repo: null, ContextClient.Service));
        var eval = await engine.EvalPurge(new EvalPurgeRequest(scope, All: false), cancellationToken).ConfigureAwait(false);
        return eval.IsError ? eval.Error : ScheduledResult.Worked;
    }
}
