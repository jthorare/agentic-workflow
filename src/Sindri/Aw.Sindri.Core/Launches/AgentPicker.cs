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
    public ValueTask<Result<AgentPick>> First(CancellationToken cancellationToken) => First(static _ => null, cancellationToken);

    /// <summary>The first agent that can start here and that suits the work.</summary>
    /// <param name="unfit">Why an agent can't do the work, after 'is'; null when it can.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <returns>The agent and the ones passed over; SND-LAUNCH-003 with each reason when none can start.</returns>
    public async ValueTask<Result<AgentPick>> First(Func<AgentId, string?> unfit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unfit);
        var usable = await Usable(AgentOrder.Agents, cancellationToken).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        List<AgentSkip> skipped = [];
        foreach (var agent in usable.Value)
        {
            if ((unfit(agent) ?? await Lacks(agent, cancellationToken).ConfigureAwait(false)) is not { } reason)
            {
                return new AgentPick(agent, skipped);
            }

            skipped.Add(new AgentSkip(agent, reason));
        }

        return SindriErrors.LaunchAgentMissing.With(skipped.Count == 0
            ? $"{AgentUse.Key} lists no agent that Sindri starts on its own (fix: add one of {string.Join(", ", AgentOrder.Agents.Select(static a => a.Value))})"
            : $"no agent can start here: {AgentSkip.List(skipped)} (fix: install one or sign in; {AgentUse.Key} says which agents this computer may use)");
    }

    /// <summary>Every agent of the order that can start here, first choice first.</summary>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <returns>The agents.</returns>
    public async ValueTask<Result<IReadOnlyList<AgentId>>> Ready(CancellationToken cancellationToken)
    {
        var usable = await Usable(AgentOrder.Agents, cancellationToken).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        List<AgentId> ready = [];
        foreach (var agent in usable.Value)
        {
            if (await Lacks(agent, cancellationToken).ConfigureAwait(false) is null)
            {
                ready.Add(agent);
            }
        }

        return ready;
    }

    private async ValueTask<string?> Lacks(AgentId agent, CancellationToken cancellationToken)
    {
        if (catalog.Resolve(agent) is not { } entry)
        {
            return "not installed";
        }

        var ready = await checks.Agent(entry, cancellationToken).ConfigureAwait(false);
        return ready.Installed ? ready.SignedIn ? null : "not signed in" : "not installed";
    }

    /// <summary>Which of <paramref name="agents"/> this computer may use, in the order given.</summary>
    /// <param name="agents">The agents.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The ones that 'workflow.agent.use' lists, or all without the key.</returns>
    public async ValueTask<Result<IReadOnlyList<AgentId>>> Usable(IReadOnlyList<AgentId> agents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agents);
        var latest = await profile.Latest(cancellationToken).ConfigureAwait(false);
        return latest.IsError ? latest.Error : agents.Where(a => AgentUse.Allows(latest.Value?.Profile, a)).ToList();
    }
}
