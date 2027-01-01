namespace Aw.Sindri.Ui.Phone.Reviews;

/// <content>What is sent: each form names the commit that is on the screen as it opens.</content>
internal sealed partial class PhoneReviewDetailViewModel
{
    private ReviewTarget? Target => CanSend && _page?.Pr is { } pr
        ? new ReviewTarget(_repo, _number, pr.Head.Sha, pr.Head.Branch, pr.Base, pr.Author, pr.Yours)
        : null;

    private void OpenReview()
    {
        if (Target is not { } target)
        {
            return;
        }

        Said = null;
        _review ??= new ReviewSubmitSheetViewModel(_context, target, Close, (Load, () => Turn(ReviewPart.Diff), said => Said = said));
        _review.Open(target);
        _show(_review);
    }

    private void OpenMerge()
    {
        if (Target is { } target)
        {
            Said = null;
            var merge = new ReviewMergeSheetViewModel(_context, target, Close, Load);
            _show(merge);
            merge.Check.Execute(parameter: null);
        }
    }

    private void Comment(ReviewFixSource source)
    {
        if (Target is { } target)
        {
            Said = null;
            _show(new ReviewFixSheetViewModel(_context, target, source, Close));
        }
        else
        {
            Said = "Nothing can be sent while this page isn't the newest commit of an open pull request. Tap Reload.";
        }
    }

    private void Close() => _show(obj: null);
}
