using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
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
internal sealed class GetLastStartService(IStartChoices choices, IAgentCatalog catalog, IStartChecks checks, ISetupFacts facts) : IService<GetLastStartRequest, LastStartView>
{
    // why: the agents the New agent form and a card's Start offer
    private static readonly AgentId[] _offered = [AgentId.From("claude-code"), AgentId.From("codex"), AgentId.From("antigravity")];

    public async ValueTask<Result<LastStartView>> Handle(GetLastStartRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var last = await choices.Last(cancellationToken).ConfigureAwait(false);
        var repos = await Repos(cancellationToken).ConfigureAwait(false);
        return new LastStartView(last.Repo, last.Agent, repos, await Agents(cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<IReadOnlyList<LastStartRepo>> Repos(CancellationToken cancellationToken)
    {
        var read = await facts.Repos(cancellationToken).ConfigureAwait(false);
        return read.IsError ? [] : [.. read.Value.Items.Lines.Select(static line => new LastStartRepo(line.Repo, line.State == SetupState.Done))];
    }

    private async ValueTask<IReadOnlyList<LastStartAgent>> Agents(CancellationToken cancellationToken)
    {
        var agents = new List<LastStartAgent>(_offered.Length);
        foreach (var id in _offered)
        {
            agents.Add(await Agent(id, cancellationToken).ConfigureAwait(false));
        }

        return agents;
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
