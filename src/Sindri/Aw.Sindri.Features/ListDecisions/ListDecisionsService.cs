using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Decisions;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListDecisions;

/// <summary>
/// The decision list (API spec §3.1): the decisions, by pending-ness and
/// by item. The pending ones come oldest first, with the open workflow questions beside them, then the decided and voided ones newest first, at most 200 of those (D6, plan Q6).
/// </summary>
/// <param name="views">The 'decisions' view.</param>
/// <param name="items">Resolves the item filter.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="callers">The caller; a read needs one.</param>
/// <param name="runs">The runs, for the item a question's run works for.</param>
internal sealed class ListDecisionsService(IViewReader views, IItemResolver items, IProjectorStatus status, ICallerContextAccessor callers, IWorkflowRunStore runs) : IService<ListDecisionsRequest, ListDecisionsResponse>
{
    private const int SettledMax = 200;

    // why: a Result can't hold null, and no filter is a good answer
    private sealed record Filter(ItemId? Item);

    public async ValueTask<Result<ListDecisionsResponse>> Handle(ListDecisionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("the decision list needs a caller");
        }

        var current = status.Current;
        var named = await Named(request.Item, caller, cancellationToken).ConfigureAwait(false);
        if (named.IsError)
        {
            return named.Error;
        }

        var item = named.Value.Item;
        var rows = await views.List<HumanDecisionRow>(ViewNames.Decisions, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var shown = Views(Ordered(rows.Value.Where(r => item is not { } only || r.Item == only), request.Pending));
        if (shown.IsError)
        {
            return shown.Error;
        }

        var questions = await Questions(request.Pending, item, cancellationToken).ConfigureAwait(false);
        if (questions.IsError)
        {
            return questions.Error;
        }

        var none = shown.Value.Count + questions.Value.Count == 0;
        return new ListDecisionsResponse(shown.Value, EmptyText.For(current, none, () => EmptyText.Decisions(request.Pending, item)), current.AsOf)
        {
            Questions = questions.Value.Count == 0 ? null : questions.Value,
        };
    }

    private async ValueTask<Result<Filter>> Named(ItemRef? reference, CallerContext caller, CancellationToken cancellationToken)
    {
        if (reference is not { } named)
        {
            return new Filter(Item: null);
        }

        var resolved = await items.Resolve(named, caller, cancellationToken).ConfigureAwait(false);
        return resolved.IsError ? resolved.Error : new Filter(resolved.Value.Id);
    }

    private static Result<IReadOnlyList<DecisionView>> Views(IEnumerable<HumanDecisionRow> rows)
    {
        var shown = new List<DecisionView>();
        foreach (var row in rows)
        {
            var view = DecisionViews.From(row);
            if (view.IsError)
            {
                return view.Error;
            }

            shown.Add(view.Value);
        }

        return shown;
    }

    private async ValueTask<Result<List<WorkflowQuestionView>>> Questions(bool? pending, ItemId? item, CancellationToken cancellationToken)
    {
        if (pending == false)
        {
            return new List<WorkflowQuestionView>();
        }

        return await PendingQuestions.Read(views, runs, item, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The pending rows oldest first, then the settled ones newest first (at most <see cref="SettledMax"/>), as <paramref name="pending"/> asks.</summary>
    private static IEnumerable<HumanDecisionRow> Ordered(IEnumerable<HumanDecisionRow> visible, bool? pending)
    {
        var rows = visible.ToList();
        var waiting = rows.Where(r => pending != false && r.State == DecisionState.Pending)
            .OrderBy(static r => r.FiledAt).ThenBy(static r => r.Id.Value, StringComparer.Ordinal);
        var settled = rows.Where(r => pending != true && r.State != DecisionState.Pending)
            .OrderByDescending(static r => r.DecidedAt ?? r.FiledAt).ThenByDescending(static r => r.Id.Value, StringComparer.Ordinal).Take(SettledMax);
        return waiting.Concat(settled);
    }
}
