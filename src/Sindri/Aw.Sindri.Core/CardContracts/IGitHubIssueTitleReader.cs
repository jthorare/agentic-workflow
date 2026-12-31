namespace Aw.Sindri.Core.CardContracts;

/// <summary>Reads one GitHub issue's title through the connected GitHub account (issue 5952).</summary>
public interface IGitHubIssueTitleReader
{
    /// <summary>The issue's title, or null when no account is connected or GitHub doesn't answer with one.</summary>
    /// <param name="issue">A 'GH-&lt;number&gt;' key and its 'owner/name' repository.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The title, or null.</returns>
    public ValueTask<string?> Title(BoardIssueRef issue, CancellationToken cancellationToken);
}
