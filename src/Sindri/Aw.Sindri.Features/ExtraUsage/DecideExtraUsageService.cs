using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>
/// Takes the owner's answer. Pause refuses the launch's requests for the day, and no other agent takes it over by itself. Fallback asks for the switch that 'sindri wf switch' asks for.
/// Approve lets one request past the cap. Each answer undoes the one before it.
/// </summary>
/// <param name="store">The asks and the approvals.</param>
/// <param name="files">Holds the switch request.</param>
/// <param name="rows">Names the ask, and says whether another agent can take over.</param>
/// <param name="log">Writes 'quota.decision'.</param>
/// <param name="callers">The caller: the owner only.</param>
/// <param name="clock">The time.</param>
internal sealed class DecideExtraUsageService(IExtraUsageStore store, ILaunchFiles files, ExtraUsageRows rows, ExtraUsageLog log,
    ICallerContextAccessor callers, TimeProvider clock)
    : IService<DecideExtraUsageRequest, ExtraUsageRow>
{
    public async ValueTask<Result<ExtraUsageRow>> Handle(DecideExtraUsageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "answering for an agent at the daily cap") is { } refusal)
        {
            return refusal;
        }

        var ask = await Ask(request, cancellationToken).ConfigureAwait(false);
        if (ask.IsError)
        {
            return ask.Error;
        }

        var row = await rows.Of(ask.Value, cancellationToken).ConfigureAwait(false);
        if (request.Action == ExtraUsageAction.Fallback && row.FallbackLockedBy is { } locked)
        {
            return SindriErrors.ModelPickLocked.With(locked);
        }

        var decided = await store.DecideAsync(new ExtraUsageDecision(request.LaunchId, request.Action, request.MaxMicroUsd), clock.GetUtcNow(),
            cancellationToken).ConfigureAwait(false);
        if (decided.IsError)
        {
            return decided.Error;
        }

        AskToSwitch(request.LaunchId, request.Action);
        var payload = new QuotaDecided(request.LaunchId, request.Action.ToString(), decided.Value.MaxMicroUsd);
        return await log.Append(EventTypes.QuotaDecision, payload, $"{request.LaunchId.Value}:{callers.Current?.CommandId.Value}",
            cancellationToken).ConfigureAwait(false) is { } refused
            ? refused
            : row with { State = decided.Value.State, MaxMicroUsd = decided.Value.MaxMicroUsd };
    }

    private async ValueTask<Result<ExtraUsageAsk>> Ask(DecideExtraUsageRequest request, CancellationToken cancellationToken)
    {
        var asks = await store.ListAsync(clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (asks.IsError)
        {
            return asks.Error;
        }

        return files.IsOpen(request.LaunchId) && asks.Value.FirstOrDefault(a => a.Launch == request.LaunchId) is { } ask
            ? ask
            : SindriErrors.ExtraUsageUnknown.With("the agent ended, or its requests fit the daily cap again");
    }

    private void AskToSwitch(LaunchId launch, ExtraUsageAction action)
    {
        if (action == ExtraUsageAction.Fallback)
        {
            _ = files.RequestSwitch(launch);
        }
        else if (files.SwitchPicked(launch) is null)   // why: a switch to an agent the owner picked by name is not this sheet's to take back
        {
            files.CancelSwitch(launch);
        }
    }
}
