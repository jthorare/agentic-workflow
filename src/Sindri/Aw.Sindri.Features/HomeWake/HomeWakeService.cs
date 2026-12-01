using Aw.Kernel;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.HomeWake;

/// <summary>The 'home-wake' sweep (home spec §5.3, #3030): each minute it wakes due snoozes and clears 'unless replied' rows whose source answered.</summary>
/// <param name="view">The Home view.</param>
/// <param name="activity">What each snoozed row's source shows now.</param>
/// <param name="writer">Appends the pass's events.</param>
/// <param name="clock">The clock.</param>
internal sealed class HomeWakeService(IHomeViewReader view, IHomeActivityReader activity, HomeRowWriter writer, TimeProvider clock) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Wakes snoozed Home rows when their time comes, and clears an 'unless replied' row once its source answers.";

    internal static ServiceName ServiceId { get; } = ServiceName.From("home-wake");

    /// <summary>Runs without a profile entry, every minute.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    // red stub: writes nothing yet
    public ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<ScheduledResult>>(ScheduledResult.Quiet);
}
