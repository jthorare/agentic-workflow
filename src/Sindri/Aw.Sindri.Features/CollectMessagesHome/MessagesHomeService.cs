using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.CollectMessagesHome;

/// <summary>
/// 'messages-home' (messages spec §9.2, M1i): runs the Messages Home collector every 30 s, the sync's cadence, so a thread that enters or leaves Needs reply
/// shows on Home within one poll. A built-in service: it runs without a profile entry.
/// </summary>
/// <param name="collector">The collector.</param>
/// <param name="clock">Now.</param>
internal sealed class MessagesHomeService(IService<CollectMessagesHomeRequest, CollectMessagesHomeResponse> collector, TimeProvider clock) : IScheduledService
{
    private const string Description = "raises a Home row for each Messages thread that asks you something, and clears it when you answered";

    /// <summary>Gets the service's name in the schedule.</summary>
    internal static ServiceName ServiceId { get; } = ServiceName.From("messages-home");

    /// <summary>Gets the cadence the scheduler uses without a profile entry.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromSeconds(30)), Description);

    /// <inheritdoc/>
    public ServiceName Identity() => ServiceId;

    /// <inheritdoc/>
    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var pass = await collector.Handle(new CollectMessagesHomeRequest(run.Grant, clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        if (pass.IsError)
        {
            return pass.Error;
        }

        var done = pass.Value;
        return done.Raised + done.Cleared == 0
            ? ScheduledResult.Quiet
            : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"raised {done.Raised}, cleared {done.Cleared}, tray {done.Tray}"));
    }
}
