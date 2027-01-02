using Aw.Kernel;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>Sending the sheet's comment and drawing its answer: posted, unknown, rate limit and the refusals (<see cref="LinearIssueSheetViewModel"/>, continued).</summary>
internal sealed partial class LinearIssueSheetViewModel
{
    private static readonly TimeSpan _sendingAfter = TimeSpan.FromMilliseconds(300);

    private async Task SendComment(string clientId, string text, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        var epoch = _epoch;
        (CommentStatus, CommentError) = (string.Empty, string.Empty);
        IsPosting = true;
        NotifyComment();
        await using var sending = _clock.CreateTimer(_ => _ui.PostOrInline(() => CommentSending(epoch)), state: null, _sendingAfter, Timeout.InfiniteTimeSpan).ConfigureAwait(true);
        await using var checking = _clock.CreateTimer(_ => _ui.PostOrInline(() => CommentChecking(epoch)), state: null, _checkAfter, Timeout.InfiniteTimeSpan).ConfigureAwait(true);
        var answer = await Api.LinearComment(url, Key, clientId, text, cancellationToken).ConfigureAwait(true);
        if (epoch != _epoch)
        {
            return;   // another issue took the sheet over meanwhile
        }

        (IsPosting, PostText) = (false, Labels.LinearPost);
        if (answer.IsSuccess)
        {
            CommentAnswered(answer.Value);
        }
        else
        {
            CommentRefused(answer.Error);
        }

        if (CommentUnknown)
        {
            CommentStatus = Labels.LinearCommentUnknown;   // also after a refused Retry: the first send may still have landed
        }

        NotifyComment();
        SettleQuestion();
    }

    private void CommentSending(int epoch)
    {
        if (IsPosting && epoch == _epoch)
        {
            PostText = Labels.LinearSending;
        }
    }

    private void CommentChecking(int epoch)
    {
        if (IsPosting && epoch == _epoch)
        {
            CommentStatus = Labels.LinearChecking(Key);
        }
    }

    private void CommentAnswered(LinearWriteOutcome outcome)
    {
        switch (outcome)
        {
            case LinearCommentPosted posted:
                CommentPosted(posted);
                break;
            case LinearWriteUnknown:
                CommentUnknown = true;
                break;
            case LinearWriteRateLimited limited:
                CommentError = Labels.LinearRateLimited(StatusText.Clock(limited.RetryAfter));
                break;
            default:
                break;
        }
    }

    private void CommentPosted(LinearCommentPosted posted)
    {
        Add(posted.Comment);
        DrawComments(_issue?.Team.Key ?? string.Empty);
        ResetComment();
        CommentStatus = Labels.LinearNotRecorded(posted.Warning) ? Labels.LinearPostedNotRecorded : posted.Slow ? Labels.LinearPostedSlow : Labels.LinearPosted;
        FocusRequested?.Invoke(this, new ValueEventArgs<LinearIssueFocus>(LinearIssueFocus.CommentBox));
    }

    private void CommentRefused(Error error)
    {
        if (string.Equals(error.Code, "SND-AUTH-002", StringComparison.Ordinal))
        {
            CanEdit = false;   // the write was refused (SND-AUTH-002): the box reads as off, with no banner
            if (!CommentUnknown)
            {
                return;
            }
        }

        // A comment is a create: with no answer from Sindri (its deadline, a reset mid-answer) the POST may have gone through, and
        // SND-UI-002 can't say it didn't. So it's unknown, the box stays locked, and Retry sends the same client id.
        if (string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            CommentUnknown = true;
            return;
        }

        var team = _issue?.Team.Key ?? string.Empty;
        CommentError = CommentUnknown ? Labels.LinearRetryError(error, team, Key) : Labels.LinearWriteError(error, team, Key);
    }
}
