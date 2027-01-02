using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Binds a board's columns to its proof workflows. A column that has a rule for the same event keeps it.</summary>
/// <param name="bindings">The board's rules.</param>
/// <param name="save">Saves one.</param>
/// <param name="progress">Waits until the new column shows.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardProofRules(BoardBindings bindings, IService<SaveBoardBindingRequest, BoardBindingResponse> save, IProjectorStatus progress)
{
    internal const string MergeColumn = "Ready to merge";
    internal const string CloseAction = "Verify & Close Board";

    private const string Enter = "enter";
    private const string Press = "action";
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(5);

    internal async ValueTask<Result<IReadOnlyList<BoardProofRule>>> Save(BoardSettingsResponse at, CancellationToken cancellationToken)
    {
        var waited = await progress.WaitFor(at.Sequence, _wait, cancellationToken).ConfigureAwait(false);
        if (waited.IsError)
        {
            return waited.Error;
        }

        var listed = await bindings.List(at.Board.Id, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        List<BoardProofRule> done = [];
        foreach (var (slug, wanted) in Wanted(at.Board))
        {
            var kept = listed.Value.Any(b => !b.Disabled && Same(b.Column, wanted.Column) && Same(b.Event, wanted.Event)
                && (wanted.ActionName is null || Same(b.ActionName, wanted.ActionName)));
            if (!kept)
            {
                var saved = await save.Handle(wanted, cancellationToken).ConfigureAwait(false);
                if (saved.IsError)
                {
                    return saved.Error;
                }
            }

            done.Add(new BoardProofRule(wanted.Column, slug, !kept));
        }

        return done;
    }

    private static IEnumerable<(string Slug, SaveBoardBindingRequest Rule)> Wanted(BoardRow board)
    {
        var columns = board.Columns;
        string Slug(string stage) => BoardProofWorkflows.SlugOf(stage, board.Id).Value;
        int At(string name) => columns.ToList().FindIndex(c => Same(c, name));

        var gate = At(BoardRow.ProofGateColumn);
        var proofgateSlug = Slug(BoardProofTemplates.ProofGate);
        yield return (proofgateSlug, new SaveBoardBindingRequest(board.Id.Value, columns[gate], Enter, proofgateSlug,
            OutcomeDestination: gate + 1 < columns.Count ? columns[gate + 1] : null));

        var merge = At(MergeColumn);
        if (merge >= 0)
        {
            var mergeSlug = Slug(BoardProofTemplates.Merge);
            yield return (mergeSlug, new SaveBoardBindingRequest(board.Id.Value, columns[merge], Enter, mergeSlug,
                OutcomeDestination: merge + 1 < columns.Count ? columns[merge + 1] : null));
        }

        if (BoardRow.DoneColumn(columns) is { } done)
        {
            var closeSlug = Slug(BoardProofTemplates.Close);
            yield return (closeSlug, new SaveBoardBindingRequest(board.Id.Value, done, Press, closeSlug, ActionName: CloseAction));
        }
    }

    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
