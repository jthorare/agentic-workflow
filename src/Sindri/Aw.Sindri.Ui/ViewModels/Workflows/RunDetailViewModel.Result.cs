using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The run page's view model (<see cref="RunDetailViewModel"/>, continued): what the finished run produced.</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>The pull request an agent step named, or null.</summary>
    public Uri? PullRequestUrl { get; private set => Set(ref field, value); }

    /// <summary>"Pull request #48".</summary>
    public string PullRequestText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the link shows.</summary>
    public bool HasPullRequest => PullRequestUrl is not null;

    /// <summary>The first line of the last agent step's answer: the review's verdict.</summary>
    public string VerdictText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the verdict shows.</summary>
    public bool HasVerdict => VerdictText.Length > 0;

    // A run that is still going has produced nothing yet.
    private void ShowResult(WorkflowRunView? run, IReadOnlyDictionary<string, string> types)
    {
        var answers = run is null || RunStatus.IsLive(run.Status) ? [] : RunResult.Answers(run, types);
        var found = RunResult.PullRequest(answers);
        PullRequestUrl = found?.Url;
        PullRequestText = found is { } pr ? Labels.WfPullRequest(pr.Number) : string.Empty;
        VerdictText = RunResult.Verdict(answers);
        OnChanged(nameof(HasPullRequest));
        OnChanged(nameof(HasVerdict));
    }
}
