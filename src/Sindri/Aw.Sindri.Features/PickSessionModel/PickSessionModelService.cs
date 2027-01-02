using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.PickSessionModel;

/// <summary>
/// Keeps a person's pick in the launch's switch request. The step's watch closes the session at the end of its turn, and the workflow
/// starts the picked agent in the same worktree.
/// </summary>
/// <param name="snapshot">The live sessions.</param>
/// <param name="picks">Whether the session's agent can be replaced.</param>
/// <param name="files">Holds the request.</param>
/// <param name="catalog">The agents.</param>
/// <param name="checks">Whether the picked agent can start.</param>
/// <param name="models">The picked agent's models.</param>
/// <param name="callers">The caller: the owner only.</param>
internal sealed class PickSessionModelService(ISessionSnapshot snapshot, SessionPicks picks, ILaunchFiles files, IAgentCatalog catalog,
    IStartChecks checks, IModelCatalog models, ICallerContextAccessor callers)
    : IService<PickSessionModelRequest, SessionModelPick>
{
    public async ValueTask<Result<SessionModelPick>> Handle(PickSessionModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "picking a step's agent") is { } refusal)
        {
            return refusal;
        }

        var launch = SessionPicks.LaunchOf(snapshot, request.Ref);
        if (launch.IsError)
        {
            return launch.Error;
        }

        var now = await picks.Of(launch.Value, cancellationToken).ConfigureAwait(false);
        if (now.LockedBy is { } locked)
        {
            return SindriErrors.ModelPickLocked.With(locked);
        }

        if (await Unusable(request, cancellationToken).ConfigureAwait(false) is { } unusable)
        {
            return unusable;
        }

        var pick = new SwitchPick(request.Agent.Value, request.Model);
        return files.RequestSwitch(launch.Value, pick)
            ? now with { Pending = pick }
            : SindriErrors.ModelPickLocked.With(SessionPicks.Ended);
    }

    // why: the running session is closed before the next one starts, so an agent that can't start must be refused now
    private async ValueTask<Error?> Unusable(PickSessionModelRequest request, CancellationToken cancellationToken)
    {
        if (catalog.Resolve(request.Agent) is not { } agent)
        {
            return SindriErrors.AgentNotReady.With($"{request.Agent.Value} is not in the agent catalog");
        }

        var ready = await checks.Agent(agent, cancellationToken).ConfigureAwait(false);
        if (ready.Refusal(agent) is { } notReady)
        {
            return notReady;
        }

        return request.Model is { } model ? await ListedModels.Refusal(models, agent, model, cancellationToken).ConfigureAwait(false) : null;
    }
}
