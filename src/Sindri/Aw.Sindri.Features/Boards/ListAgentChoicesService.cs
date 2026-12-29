using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>Lists the agents a person can pick, with their models (issue 5696): the list of a card, plus Cursor. It starts no agent.</summary>
/// <param name="catalog">The agents Sindri knows.</param>
/// <param name="checks">Whether an agent can start on this computer.</param>
/// <param name="models">Each agent's models.</param>
/// <param name="clock">The clock.</param>
internal sealed class ListAgentChoicesService(IAgentCatalog catalog, IStartChecks checks, IModelCatalog models, TimeProvider clock)
    : IService<ListAgentChoicesRequest, ListAgentChoicesResponse>
{
    private const string Cursor = "cursor";
    private const string Unread = "its model list could not be read";

    public async ValueTask<Result<ListAgentChoicesResponse>> Handle(ListAgentChoicesRequest request, CancellationToken cancellationToken)
    {
        // why: a card's list has a line at its end for a picked agent that is none of its own three; that is how Cursor gets one
        var picked = catalog.Resolve(AgentId.From(Cursor)) is null ? CardAgents.Claude : Cursor;
        var offered = await CardSeatChoices.Offered(picked, catalog, checks, cancellationToken).ConfigureAwait(false);

        // why: each list may run the agent's own command, up to 10 s; asked together, the slowest one is the whole wait
        return new ListAgentChoicesResponse(await Task.WhenAll(offered.Select(agent => WithModels(agent, cancellationToken))).ConfigureAwait(false));
    }

    private async Task<AgentChoice> WithModels(CardSeatChoice agent, CancellationToken cancellationToken)
    {
        var listed = Read(agent.Id, await models.ModelsOf(agent.Id, cancellationToken).ConfigureAwait(false));
        var installed = !string.Equals(agent.Missing, CardSeatChoices.Lacks(ready: null), StringComparison.Ordinal);
        return new AgentChoice(
            agent.Id,
            agent.Name,
            CanStart: agent.Missing is null,
            agent.Missing,
            [.. ModelBands.Rank(listed).Select(static m => new AgentChoiceModel(m.Model.Slug, m.Model.DisplayName))],
            installed && listed.Count == 0 ? Unread : null,
            clock.GetUtcNow());
    }

    // why: when Cursor's own list can't be read, the catalog gives the documented one, and nobody checked that those models are there
    private static IReadOnlyList<ModelFacts> Read(AgentId agent, IReadOnlyList<ModelFacts> listed) =>
        string.Equals(agent.Value, Cursor, StringComparison.Ordinal) ? [.. listed.Where(static m => m.Source != ModelSource.Catalog)] : listed;
}
