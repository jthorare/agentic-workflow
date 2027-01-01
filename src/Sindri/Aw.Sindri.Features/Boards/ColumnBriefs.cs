using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads a card's brief from its column's rule, active offered workflows and configured scoped memories.</summary>
[AwService(AwServiceLifetime.Scoped, typeof(ICardColumnBrief))]
internal sealed class ColumnBriefs(BoardBindings store, ICardColumnEntry entries, IColumnMemoryRecall? memoryRecall = null) : ICardColumnBrief
{
    public ValueTask<Result<CardColumnBrief?>> Current(BoardCardDetail card, CancellationToken cancellationToken) =>
        Current(card, includeMemories: true, cancellationToken);

    public async ValueTask<Result<CardColumnBrief?>> Current(BoardCardDetail card, bool includeMemories, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var rules = await store.Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, card.Card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (rules.IsError || rules.Value.FirstOrDefault(r => BoardBindingRules.HoldsFor(r, card.Card)) is not { } rule)
        {
            return rules.IsError ? rules.Error : Results.Success<CardColumnBrief?>(value: null);
        }

        var entry = await entries.Current(card, cancellationToken).ConfigureAwait(false);
        if (entry.IsError)
        {
            return entry.Error;
        }

        var offered = await Offered(rule.Workflows ?? [], cancellationToken).ConfigureAwait(false);
        if (offered.IsError)
        {
            return offered.Error;
        }

        var facts = includeMemories
            ? await Recalled(card, rule, cancellationToken).ConfigureAwait(false)
            : Results.Success<IReadOnlyList<string>?>(value: null);
        return facts.IsError
            ? facts.Error
            : new CardColumnBrief(entry.Value.Column, entry.Value.Entry, rule.Skills is { Count: > 0 }, rule.Guidance, offered.Value)
            {
                ScopedFacts = facts.Value is { Count: > 0 } ? facts.Value : null,
            };
    }

    private async ValueTask<Result<IReadOnlyList<string>?>> Recalled(BoardCardDetail card, BoardBindingRow rule, CancellationToken cancellationToken)
    {
        if (memoryRecall is null || rule.MemoryNames is not { Count: > 0 } memoryNames)
        {
            return Results.Success<IReadOnlyList<string>?>(value: null);
        }

        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, card.Card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var repo = board.Value?.Repo;
        var query = QueryFor(card.Card, repo);
        var recalled = await memoryRecall
            .Recall(memoryNames, query, repo, rule.MemoryLimit ?? BoardBindings.DefaultMemoryLimit, cancellationToken)
            .ConfigureAwait(false);
        return recalled.IsError ? recalled.Error : Results.Success<IReadOnlyList<string>?>(recalled.Value);
    }

    private static string QueryFor(BoardCardRow card, string? repo) =>
        string.Join(' ', new[] { repo, card.Column, card.Title, card.IssueKey }.Where(static s => !string.IsNullOrWhiteSpace(s)));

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
