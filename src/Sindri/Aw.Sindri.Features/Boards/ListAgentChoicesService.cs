using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Features.Boards;

/// <summary>Lists the agents a person can pick, with their models and the usage each has left (issue 5696): the list of a card, plus Cursor. It starts no agent.</summary>
/// <param name="catalog">The agents Sindri knows.</param>
/// <param name="checks">Whether an agent can start on this computer.</param>
/// <param name="models">Each agent's models.</param>
/// <param name="limits">One reader per provider that writes its usage on this computer.</param>
/// <param name="stops">The agents whose sessions stopped on their limit.</param>
/// <param name="clock">The clock.</param>
[AwQuery]
internal sealed class ListAgentChoicesService(IAgentCatalog catalog, IStartChecks checks, IModelCatalog models, IEnumerable<IUsageLimitReader> limits, AgentLimitStops stops, TimeProvider clock)
    : IService<ListAgentChoicesRequest, ListAgentChoicesResponse>
{
    private const string Cursor = "cursor";
    private const string Unread = "its model list could not be read";

    public async ValueTask<Result<ListAgentChoicesResponse>> Handle(ListAgentChoicesRequest request, CancellationToken cancellationToken)
    {
        // why: a card's list has a line at its end for a picked agent that is none of its own three; that is how Cursor gets one
        var picked = catalog.Resolve(AgentId.From(Cursor)) is null ? CardAgents.Claude : Cursor;
        var offered = await CardSeatChoices.Offered(picked, catalog, checks, cancellationToken).ConfigureAwait(false);

        var stopped = await stops.Read(cancellationToken).ConfigureAwait(false);
        var figures = limits.Select(static reader => reader.Read()).ToDictionary(static figure => figure.Provider, StringComparer.Ordinal);
        AgentRoomReading RoomOf(AgentId agent) =>
            AgentRoomReading.Of(figures.GetValueOrDefault(agent.Value), stopped.TryGetValue(agent, out var at) ? at : null, clock.GetUtcNow());

        // why: each list may run the agent's own command, up to 10 s; asked together, the slowest one is the whole wait
        return new ListAgentChoicesResponse(await Task.WhenAll(offered.Select(agent => WithModels(agent, RoomOf(agent.Id), cancellationToken))).ConfigureAwait(false));
    }

    private async Task<AgentChoice> WithModels(CardSeatChoice agent, AgentRoomReading room, CancellationToken cancellationToken)
    {
        var listed = Read(agent.Id, await models.ModelsOf(agent.Id, cancellationToken).ConfigureAwait(false));
        var installed = !string.Equals(agent.Missing, CardSeatChoices.Lacks(ready: null), StringComparison.Ordinal);
        return new AgentChoice(
            agent.Id,
            agent.Name,
            CanStart: agent.Missing is null,
            agent.Missing,
            [.. ModelBands.Rank(listed).Select(static m => new AgentChoiceModel(m.Model.Slug, m.Model.DisplayName, EffortOf(m.Model)))],
            installed && listed.Count == 0 ? Unread : null,
            room.ObservedAt ?? clock.GetUtcNow(),
            room.Room,
            room.ResetsAt,
            room.PercentLeft);
    }

    private static AgentChoiceEffort? EffortOf(ModelFacts model) =>
        model.Efforts is { Count: > 0 } values ? new AgentChoiceEffort(values, model.DefaultEffort) : null;

    // why: when Cursor's own list can't be read, the catalog gives the documented one, and nobody checked that those models are there
    private static IReadOnlyList<ModelFacts> Read(AgentId agent, IReadOnlyList<ModelFacts> listed) =>
        string.Equals(agent.Value, Cursor, StringComparison.Ordinal) ? [.. listed.Where(static m => m.Source != ModelSource.Catalog)] : listed;
}
