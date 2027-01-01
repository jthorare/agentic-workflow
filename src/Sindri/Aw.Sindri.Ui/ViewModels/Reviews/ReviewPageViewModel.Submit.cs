using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

internal sealed partial class ReviewPageViewModel
{
    /// <summary>True when a comment review can be sent: the page shows the pull request's newest commit.</summary>
    public bool CommentEnabled { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    public string CommentText => Labels.ReviewSubmitComment;

    public string RequestChangesText => Labels.ReviewSubmitRequestChanges;

    public string ApproveText => Labels.ReviewSubmitApprove;
#pragma warning restore CA1822, MA0041

    /// <summary>The box a review is written in.</summary>
    public ReviewSubmitViewModel Submit { get; }

    // why: a review names the commit on screen, so none is sent while that may be old
    private void BindSubmit(ReviewPage? page)
    {
        var target = page is { Offline: null, Pr: var pr } && _url is { } url ? new ReviewSubmitTarget(url, pr.Repo, pr.Number, pr.Head.Sha, pr.Head.Sha7) : null;
        _ = Submit.Bind(target, PullKey, CancellationToken.None);
    }
}
