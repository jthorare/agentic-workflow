using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>Why a card put on a board by hand goes hands-off with it: its issue is closed, so <see cref="BoardClosedIssueSweep"/> would take it straight back off.</summary>
internal static class ClosedIssueHold
{
    /// <summary>The reason to hold the card, or null when its issue is open.</summary>
    /// <param name="issues">Which tracker issues are closed.</param>
    /// <param name="key">The card's issue key.</param>
    /// <param name="repo">The board's repository, or null.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The reason as the card's history shows it, or null.</returns>
    internal static async ValueTask<string?> Reason(IClosedIssueIndex issues, string key, string? repo, CancellationToken cancellationToken)
    {
        var closed = await issues.Closed([new BoardIssueRef(key.Trim(), repo)], cancellationToken).ConfigureAwait(false);
        return closed.IsError ? "Hands-off: the issue's state could not be read, so automatic cleanup is held"
            : closed.Value.Contains(key.Trim()) ? "Hands-off: the issue is closed, so automatic cleanup would remove the card again"
            : null;
    }
}
