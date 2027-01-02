namespace Aw.Sindri.Core.CardContracts;

/// <summary>Reads one GitHub issue's text through the connected GitHub account (issue 6181).</summary>
public interface IGitHubIssueBodyReader
{
    /// <summary>The issue's text as GitHub holds it, or why there is none. It never fails: a fault is a status.</summary>
    /// <param name="issue">A 'GH-&lt;number&gt;' key and its 'owner/name' repository.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The answer.</returns>
    public ValueTask<IssueBodyRead> Body(BoardIssueRef issue, CancellationToken cancellationToken);
}
