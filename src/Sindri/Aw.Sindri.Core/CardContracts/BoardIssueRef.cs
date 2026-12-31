namespace Aw.Sindri.Core.CardContracts;

/// <summary>A tracker issue attached to a board card: its normalized key (e.g. 'GH-5512' or 'FRN-8949') and the board's 'owner/name' GitHub repository when known.</summary>
/// <param name="Key">The tracker issue key.</param>
/// <param name="Repo">The board's 'owner/name' repository for GitHub issues, or null.</param>
public sealed record BoardIssueRef(string Key, string? Repo)
{
    /// <summary>Whether the key names a GitHub issue, and which: 'GH-42' and '#42' are the card's repo's, 'owner/name#42' names its own. Any other key is a tracker's.</summary>
    /// <param name="repo">'owner/name' the issue is in; null when the key names none and the card has none.</param>
    /// <param name="number">The issue's number.</param>
    /// <returns>True for a GitHub key.</returns>
    public bool TryGitHub(out string? repo, out int number)
    {
        var key = Key.Trim();
        var hash = key.LastIndexOf('#');
        var bare = key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase);
        repo = hash > 0 && !bare ? key[..hash] : Repo?.Trim();
        number = 0;
        var digits = bare ? key[3..] : hash >= 0 ? key[(hash + 1)..] : string.Empty;
        // why: a key with text before its '#' made 'repo' that text, so it is not null there
        return (bare || hash <= 0 || repo!.Split('/') is [{ Length: > 0 }, { Length: > 0 }])
            && int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number) && number > 0;
    }
}
