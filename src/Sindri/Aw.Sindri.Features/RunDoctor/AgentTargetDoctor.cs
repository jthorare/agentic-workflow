using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.RunDoctor;

/// <summary>
/// What the profile says about agents (L21): the 'agent:target' row when 'workflow.agent.target' is set, which warns when that agent can't take a Step's policy, and the 'agent:use' row when more than
/// one agent can start here and nothing says which of them this computer may use.
/// </summary>
internal sealed class AgentTargetDoctor(IApprovedProfile approved, IAgentCatalog catalog, AgentPicker picker) : IDoctorChecks
{
    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        if (latest is not { IsSuccess: true, Value: { } loaded })
        {
            return [];
        }

        var agent = loaded.Profile.Workflow?.Agent;
        return [.. new[] { Target(agent?.Target), agent?.Use is null ? await Use(cancellationToken).ConfigureAwait(false) : null }.OfType<DoctorCheck>()];
    }

    private DoctorCheck? Target(AgentId? target)
    {
        if (target is not { } id)
        {
            return null;
        }

        return AgentTargetWarning.For(id, catalog) is { } line
            ? new DoctorCheck(AgentTargetWarning.Name, CheckState.Warn, line, "set workflow.agent.target to an agent whose policy form is supported")
            : new DoctorCheck(AgentTargetWarning.Name, CheckState.Ok, $"workflow.agent.target '{id.Value}' no longer picks the agent of a workflow step; only the Mate and recipes use it. {AgentUse.Key} says which agents this computer may use.", Fix: null);
    }

    private async ValueTask<DoctorCheck?> Use(CancellationToken cancellationToken)
    {
        var ready = await picker.Ready(cancellationToken).ConfigureAwait(false);
        return ready is { IsSuccess: true, Value: { Count: > 1 } agents }
            ? new DoctorCheck("agent:use", CheckState.Ok, $"{string.Join(", ", agents.Select(AgentOrder.Name))} can start here, and a start that names no agent takes {AgentOrder.Name(agents[0])}. {AgentUse.Key} limits them.", Fix: null)
            : null;
    }
}
