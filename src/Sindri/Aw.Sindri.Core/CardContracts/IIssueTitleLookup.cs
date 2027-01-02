namespace Aw.Sindri.Core.CardContracts;

/// <summary>Looks up a real tracker issue's title and source identity by key (e.g. 'FRN-8949'), without calling external networks.</summary>
public interface IIssueTitleLookup
{
    /// <summary>Returns the stored issue's title and source, or null when not found in the local index.</summary>
    /// <param name="issueKey">The tracker issue key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The match, or null.</returns>
    public ValueTask<IssueTitleMatch?> Find(string issueKey, CancellationToken cancellationToken);
}
