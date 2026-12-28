using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Launches;

/// <summary>Takes the agent for a start that names none: the first of <see cref="AgentOrder"/> that this computer may use (<see cref="AgentUse"/>), that is installed and signed in (L21).</summary>
/// <param name="catalog">The agents Sindri knows.</param>
/// <param name="checks">Whether an agent is installed and signed in.</param>
/// <param name="profile">The live profile, for the agents this computer may use.</param>
public sealed class AgentPicker(IAgentCatalog catalog, IStartChecks checks, IApprovedProfile profile)
{
    /// <summary>The first agent that can start here.</summary>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <returns>The agent and the ones passed over; SND-LAUNCH-003 with each reason when none can start.</returns>
    public async ValueTask<Result<AgentPick>> First(CancellationToken cancellationToken)
    {
        _ = (catalog, checks, profile);
        await Task.CompletedTask.ConfigureAwait(false);
        throw new NotSupportedException();
    }

    /// <summary>Which of <paramref name="agents"/> this computer may use, in the order given.</summary>
    /// <param name="agents">The agents.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The ones that 'workflow.agent.use' lists, or all without the key.</returns>
    public async ValueTask<Result<IReadOnlyList<AgentId>>> Usable(IReadOnlyList<AgentId> agents, CancellationToken cancellationToken)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        throw new NotSupportedException();
    }
}
