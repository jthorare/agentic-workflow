using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.GetLastStart;

/// <summary>
/// Answers the choice <see cref="IStartChoices"/> holds (a missing or unreadable file is an answer with both members null, never an error), the repos as setup counts them, and whether each agent a
/// person can start is ready, asked of the same <see cref="IStartChecks"/> a start and a card ask. Names only: no folder leaves here.
/// </summary>
/// <param name="choices">The last-start file.</param>
/// <param name="catalog">The agent catalog.</param>
/// <param name="checks">Whether an agent is ready.</param>
/// <param name="facts">The repos, as setup counts them.</param>
/// <param name="picker">The agents this computer may use.</param>
internal sealed class GetLastStartService(IStartChoices choices, IAgentCatalog catalog, IStartChecks checks, ISetupFacts facts, AgentPicker picker) : IService<GetLastStartRequest, LastStartView>
{
    public async ValueTask<Result<LastStartView>> Handle(GetLastStartRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var usable = await picker.Usable(AgentOrder.Agents, cancellationToken).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        var last = await choices.Last(cancellationToken).ConfigureAwait(false);
        var repos = await Repos(cancellationToken).ConfigureAwait(false);
        var agents = await Agents(usable.Value, cancellationToken).ConfigureAwait(false);
        var agent = last.Agent is { } remembered && agents.Any(a => string.Equals(a.Id.Value, remembered, StringComparison.Ordinal)) ? remembered : null;
        return new LastStartView(last.Repo, agent, repos, agents);
    }

    private async ValueTask<IReadOnlyList<LastStartRepo>> Repos(CancellationToken cancellationToken)
    {
        var read = await facts.Repos(cancellationToken).ConfigureAwait(false);
        return read.IsError ? [] : [.. read.Value.Items.Lines.Select(static line => new LastStartRepo(line.Repo, line.State == SetupState.Done))];
    }

    // why: the agent a start without a named one takes stands first: the first ready one of the order (L21)
    private async ValueTask<IReadOnlyList<LastStartAgent>> Agents(IReadOnlyList<AgentId> usable, CancellationToken cancellationToken)
    {
        var agents = new List<LastStartAgent>(usable.Count);
        foreach (var id in usable)
        {
            agents.Add(await Agent(id, cancellationToken).ConfigureAwait(false));
        }

        var first = await picker.First(cancellationToken).ConfigureAwait(false);
        return [.. agents.OrderByDescending(a => first.IsSuccess && a.Id == first.Value.Agent)];
    }

    private async ValueTask<LastStartAgent> Agent(AgentId id, CancellationToken cancellationToken)
    {
        if (catalog.Resolve(id) is not { } entry)
        {
            return new LastStartAgent(id, id.Value, Installed: false, SignedIn: false, id.Value);
        }

        var ready = await checks.Agent(entry, cancellationToken).ConfigureAwait(false);
        return new LastStartAgent(id, entry.Label, ready.Installed, ready.SignedIn, Path.GetFileName(ready.SignInCommand));   // why: a launcher entry may name its executable by path
    }
}
