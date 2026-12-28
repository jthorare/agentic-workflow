using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a card says of Sindri's newest review of its pull request (issue 7055).</summary>
/// <param name="Pull">The pull request, as 'owner/name#42'.</param>
/// <param name="Status">The run's status.</param>
/// <param name="Head">The commit that was reviewed; empty without a result.</param>
/// <param name="Moved">True when the pull request got a commit while the review ran.</param>
/// <param name="Findings">How many findings it has; null without a result.</param>
/// <param name="IsPartly">True when the review left files unread.</param>
internal sealed record BoardReview(string Pull, string Status, string Head, bool Moved, int? Findings, bool IsPartly)
{
    /// <summary>The review a run made; null when the run names no pull request.</summary>
    internal static BoardReview? Of(WorkflowRunView run)
    {
        if (ReviewRunResult.PullOf(run) is not { } address)
        {
            return null;
        }

        var pull = BoardPull.OfAddress(address);
        return string.Equals(run.Status, "succeeded", StringComparison.Ordinal) && ReviewRunResult.Read(run) is { } result
            ? new BoardReview(pull, run.Status, result.Head, result.Moved, result.Findings.Count + result.More, result.Unread.Count > 0)
            : new BoardReview(pull, run.Status, string.Empty, Moved: false, Findings: null, IsPartly: false);
    }

    /// <summary>"running", "3 findings", "failed"; empty for a review that left nothing to say.</summary>
    /// <param name="head">The pull request's newest commit; null when it is not known.</param>
    internal string Words(string? head)
    {
        if (ReviewFindingsViewModel.IsGoing(Status))
        {
            return Labels.BoardReviewRunning;
        }

        if (Findings is not { } count)
        {
            return string.Equals(Status, "failed", StringComparison.Ordinal) ? Labels.BoardReviewFailed : string.Empty;
        }

        var isOlder = Moved || (head is not null && !string.Equals(head, Head, StringComparison.OrdinalIgnoreCase));
        return Labels.BoardReviewFindings(count, IsPartly, isOlder);
    }
}
