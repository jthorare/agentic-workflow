using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which id a binding is saved under. A renamed column keeps its bindings' ids (issue 6105), so the id derived from a name can't be trusted alone.</summary>
internal sealed partial class BoardBindings
{
    private async ValueTask<Result<BoardBindingId>> IdOf(SaveBoardBindingRequest request, ResolvedBinding r, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.Id) && BoardBindingId.TryFrom(request.Id.Trim(), out var given))
        {
            return given;
        }

        var saved = await Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, r.Board.Id.Value, cancellationToken).ConfigureAwait(false);
        return saved.IsError ? saved.Error : SameOrFree(saved.Value, request.ActionName, r);
    }

    private static BoardBindingId SameOrFree(IReadOnlyList<BoardBindingRow> saved, string? actionName, ResolvedBinding r)
    {
        var action = NormalizedAction(r.Event, actionName);
        var same = saved.FirstOrDefault(b => Alike(b.Column, r.Column) && Alike(b.Event, r.Event) && Alike(b.Workflow.Value, r.Slug.Value) && Alike(b.ActionName, action));
        if (same is not null)
        {
            return same.Id;
        }

        var id = BoardBindingRules.IdFor(r.Board.Id, r.Column, r.Event, r.Slug.Value, actionName);
        for (var salt = 2; saved.Any(b => b.Id == id); salt++)
        {
            id = BoardBindingRules.IdFor(r.Board.Id, r.Column, r.Event, r.Slug.Value, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{actionName}#{salt}"));
        }

        return id;
    }

    private static bool Alike(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
