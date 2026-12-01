namespace Aw.Sindri.Core.Notes;

/// <summary>What a reference in a note points at (notes page spec §4.7).</summary>
public enum NoteRefKind
{
    /// <summary>A GitHub pull request, named by a /pull/ URL.</summary>
    GitHubPullRequest,

    /// <summary>A GitHub issue, named by an /issues/ URL.</summary>
    GitHubIssue,

    /// <summary>A GitHub pull request or issue: "owner/repo#12" and "#12" do not say which.</summary>
    GitHubItem,

    /// <summary>A Linear issue: a key such as ENG-45 or a linear.app URL.</summary>
    Linear,
}
