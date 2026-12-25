using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.RunNaming;

internal static class RunSubjects
{
    // why: the name is an extra on the row, so a view that can't be read leaves the run unnamed instead of failing the list
    internal static async ValueTask<string?> For(IViewReader? views, string trigger, CancellationToken cancellationToken)
    {
        BoardCardRow? card = null;
        if (views is not null && RunSubject.CardOf(trigger) is { } id)
        {
            var read = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
            card = read.IsSuccess ? read.Value : null;
        }

        return RunSubject.Of(trigger, card);
    }
}
