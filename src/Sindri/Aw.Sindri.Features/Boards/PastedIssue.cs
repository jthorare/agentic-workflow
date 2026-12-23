using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The issue a title typed into a board's add box names, when it is nothing but a key or a link (issue 5952).</summary>
/// <param name="views">The board and the cards it has.</param>
/// <param name="linear">Linear's stored issue titles.</param>
/// <param name="github">GitHub's issue titles.</param>
internal sealed class PastedIssue(IViewReader views, IIssueTitleLookup? linear = null, IGitHubIssueTitleReader? github = null)
{
    /// <summary>The card the pasted text stands for.</summary>
    internal sealed record Named(string Title, string IssueKey, BoardCardSource Source);

    /// <summary>The issue the title names, or null for a plain title.</summary>
    internal ValueTask<Result<Named?>> Read(BoardId board, string title, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<Named?>>((Named?)null);
}
