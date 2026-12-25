using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether a board name is free for the repo a board reads (issues 5044, 6105).</summary>
internal static class BoardNameCheck
{
    /// <summary>SND-BOARD-409 when another open board reading <paramref name="repo"/> holds <paramref name="name"/> (case ignored).</summary>
    internal static async ValueTask<Result<Unit>> Free(IViewReader views, string? repo, string name, BoardId? self, CancellationToken cancellationToken)
    {
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        return boards.Value.Any(b => !b.Archived && (self is not { } own || b.Id != own) && DefaultBoard.Reads(b, repo) && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase))
            ? SindriErrors.BoardNameTaken.With($"A board named '{name}' already exists for {repo ?? "every repo"} (sindri board list shows them). Pick another name.")
            : Unit.Value;
    }
}
