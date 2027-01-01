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
    /// <summary>The agent of a start that names none: 'workflow.agent.target' when it is set and this computer may use it (issue 7468), else the first of the order that can start here.</summary>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <param name="forRead">Reads an invalid profile as the last good one, for a read that only shows the agent.</param>
    /// <returns>The agent and the ones passed over; SND-LAUNCH-003 with each reason when none can start. The profile's target is answered unchecked: its start says what it lacks.</returns>
    public async ValueTask<Result<AgentPick>> First(CancellationToken cancellationToken, bool forRead = false)
    {
        var loaded = await Load(forRead, cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        if (TargetOf(loaded.Value?.Profile) is { } target)
        {
            return new AgentPick(target, []);
        }

        var usable = await Usable(AgentOrder.Agents, cancellationToken, forRead).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        List<AgentSkip> skipped = [];
        foreach (var agent in usable.Value)
        {
            if (await Lacks(agent, cancellationToken).ConfigureAwait(false) is not { } reason)
            {
                return new AgentPick(agent, skipped);
            }

            skipped.Add(new AgentSkip(agent, reason));
        }

        return SindriErrors.LaunchAgentMissing.With(skipped.Count == 0
            ? $"{AgentUse.Key} lists no agent that Sindri starts on its own (fix: add one of {string.Join(", ", AgentOrder.Agents.Select(static a => a.Value))})"
            : $"no agent can start here: {AgentSkip.List(skipped)} (fix: install one or sign in; {AgentUse.Key} says which agents this computer may use)");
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
    /// <param name="forRead">As for <see cref="First"/>.</param>
    /// <returns>The ones that 'workflow.agent.use' lists, or all without the key.</returns>
    public async ValueTask<Result<IReadOnlyList<AgentId>>> Usable(IReadOnlyList<AgentId> agents, CancellationToken cancellationToken, bool forRead = false)
    {
        ArgumentNullException.ThrowIfNull(agents);
        var latest = await Load(forRead, cancellationToken).ConfigureAwait(false);
        return latest.IsError ? latest.Error : agents.Where(a => AgentUse.Allows(latest.Value?.Profile, a)).ToList();
    }

    /// <summary>The agent a card shows and gets when nothing was chosen for it. With none that can start it is still one, so the refusal at its start names it.</summary>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <param name="forRead">As for <see cref="First"/>.</param>
    /// <returns>The agent, or why the profile can't be read.</returns>
    public async ValueTask<Result<AgentId>> Default(CancellationToken cancellationToken, bool forRead = false)
    {
        // why: a read of a profile that can't be read shows what a computer without one gets (#3435)
        if (forRead && (await profile.Latest(cancellationToken).ConfigureAwait(false)).IsError)
        {
            return AgentId.From("claude-code");
        }

        var first = await First(cancellationToken, forRead).ConfigureAwait(false);
        if (first.IsSuccess)
        {
            return first.Value.Agent;
        }

        var usable = await Usable(AgentOrder.Agents, cancellationToken, forRead).ConfigureAwait(false);
        return usable.IsError ? usable.Error : usable.Value.Count > 0 ? usable.Value[0] : first.Error;
    }

    private static AgentId? TargetOf(SindriProfile? profile) =>
        profile?.Workflow?.Agent?.Target is { } target && AgentUse.Allows(profile, target) ? target : null;

    private ValueTask<Result<LoadedProfile?>> Load(bool forRead, CancellationToken cancellationToken) =>
        forRead ? profile.ForRead(cancellationToken) : profile.Latest(cancellationToken);
}
