namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The draft pull request an 'open_draft_pr' node left (issue 6266).</summary>
/// <param name="Link">The pull request's link.</param>
/// <param name="Number">Its number.</param>
/// <param name="Branch">The remote branch Sindri pushed to.</param>
/// <param name="Sha">The commit the branch holds.</param>
/// <param name="Outcome">One of <see cref="Opened"/>, <see cref="Updated"/> and <see cref="Unchanged"/>.</param>
public sealed record DraftPullMade(string Link, int Number, string Branch, string Sha, string Outcome)
{
    /// <summary>The outcome of a node that opened the pull request.</summary>
    public const string Opened = "opened";

    /// <summary>The outcome of a node that pushed a newer commit to the card's open pull request.</summary>
    public const string Updated = "updated";

    /// <summary>The outcome of a node that found the pull request at the same commit: a second run, or a retry after a cut.</summary>
    public const string Unchanged = "unchanged";
}
