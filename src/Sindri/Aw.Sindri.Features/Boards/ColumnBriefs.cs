using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads a card's brief from its column's rule and the workflows that are active now.</summary>
internal sealed class ColumnBriefs(BoardBindings store, ICardColumnEntry entries) : ICardColumnBrief
{
    public async ValueTask<Result<CardColumnBrief?>> Current(BoardCardDetail card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var rules = await store.Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, card.Card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (rules.IsError || rules.Value.FirstOrDefault(r => BoardBindingRules.HoldsFor(r, card.Card)) is not { } rule)
        {
            return rules.IsError ? rules.Error : Results.Success<CardColumnBrief?>(value: null);
        }

        var entry = await entries.Current(card, cancellationToken).ConfigureAwait(false);
        var offered = entry.IsError ? entry.Error : await Offered(rule.Workflows ?? [], cancellationToken).ConfigureAwait(false);
        return offered.IsError
            ? offered.Error
            : new CardColumnBrief(entry.Value.Column, entry.Value.Entry, rule.Skills is { Count: > 0 }, rule.Guidance, offered.Value);
    }

    // why: a workflow that was turned off or deleted since can't be called, so the agent doesn't hear of it
    private async ValueTask<Result<IReadOnlyList<ColumnWorkflow>>> Offered(IReadOnlyList<WorkflowSlug> slugs, CancellationToken cancellationToken)
    {
        var active = await store.LoadActiveWorkflows(slugs, cancellationToken).ConfigureAwait(false);
        return active.IsError
            ? active.Error
            : Results.Success<IReadOnlyList<ColumnWorkflow>>([.. slugs.Select(s => active.Value.GetValueOrDefault(s.Value)?.Revision is { } revision ? Of(s, revision.Spec) : null).OfType<ColumnWorkflow>()]);
    }

    private static ColumnWorkflow Of(WorkflowSlug slug, GraphSpec spec) =>
        new(slug, string.IsNullOrWhiteSpace(spec.Description) ? spec.Name : spec.Description, [.. WorkflowInputs.Of(spec).Select(static i => new ColumnWorkflowInput(i.Name, i.Required))]);
}
