using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

// a rule's id is derived from its column's name, which a rename leaves behind (issue 6105)
internal sealed partial class BoardBindings
{
    private async ValueTask<Result<BoardBindingId>> IdFor(SaveBoardBindingRequest request, ResolvedBinding r, CancellationToken cancellationToken)
    {
        var derived = ParseOrDeriveId(request, r);
        if (!string.IsNullOrWhiteSpace(request.Id))
        {
            return derived;
        }

        var held = await Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, r.Board.Id.Value, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        var action = NormalizedAction(r.Event, request.ActionName);
        var same = held.Value.FirstOrDefault(b => string.Equals(b.Column, r.Column, StringComparison.OrdinalIgnoreCase) && string.Equals(b.Event, r.Event, StringComparison.Ordinal)
            && b.Workflow == r.Slug && string.Equals(b.ActionName, action, StringComparison.OrdinalIgnoreCase));
        if (same is not null)
        {
            return same.Id;
        }

        // why: a rule that moved with its renamed column still holds the old name's id, and a new column by the old name must not overwrite it
        var free = derived;
        for (var next = 2; held.Value.Any(b => b.Id == free); next++)
        {
            free = BoardBindingRules.IdFor(r.Board.Id, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{r.Column}\n{next}"), r.Event, r.Slug?.Value ?? string.Empty, request.ActionName);
        }

        return free;
    }
}
