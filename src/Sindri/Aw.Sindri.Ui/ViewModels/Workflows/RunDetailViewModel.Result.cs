namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The run page's view model (<see cref="RunDetailViewModel"/>, continued): what the finished run produced.</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>The pull request an agent step named.</summary>
    public Uri? PullRequestUrl { get; }

    /// <summary>"Pull request #48".</summary>
    public string PullRequestText { get; } = string.Empty;

    /// <summary>True when the link shows.</summary>
    public bool HasPullRequest => PullRequestUrl is not null;

    /// <summary>The first line of the last agent step's answer.</summary>
    public string VerdictText { get; } = string.Empty;

    /// <summary>True when the verdict shows.</summary>
    public bool HasVerdict => VerdictText.Length > 0;
}
