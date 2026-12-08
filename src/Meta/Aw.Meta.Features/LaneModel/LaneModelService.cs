using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.LaneModel;

/// <summary>
/// Moves a live Claude lane to another Claude model with /model, in its own pane, keeping its context: the guard refuses a lane or model
/// that can't take it, then the runner closes the limit menu, types /model, checks Claude Code's confirmation and records the model in routing.lanes.
/// A dry run lists the steps and sends nothing.
/// </summary>
/// <param name="config">The team config.</param>
/// <param name="guard">The refusals.</param>
/// <param name="runner">The switch itself.</param>
internal sealed class LaneModelService(IMetaConfig config, LaneModelGuard guard, LaneModelRunner runner) : IService<LaneModelRequest, LaneModelResponse>
{
    public async ValueTask<Result<LaneModelResponse>> Handle(LaneModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var team = await config.Load(cancellationToken).ConfigureAwait(false);
        if (team.IsError)
        {
            return team.Error;
        }

        var plan = await guard.Check(team.Value, request, cancellationToken).ConfigureAwait(false);
        if (plan.IsError)
        {
            return plan.Error;
        }

        return request.DryRun
            ? new LaneModelResponse(plan.Value.Lane, plan.Value.Model, DryRun: true, LaneModelRunner.Steps(plan.Value), MenuDismissed: false, Confirmation: null, Resumed: false)
            : await runner.Run(plan.Value, cancellationToken).ConfigureAwait(false);
    }
}
