using Aw.Kernel;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>Sending a thread's reply and drawing its answer (<see cref="CommentThreadViewModel"/>, continued).</summary>
internal sealed partial class CommentThreadViewModel
{
    private async Task Send(string clientId, string text, CancellationToken cancellationToken)
    {
        if (_panel.Target is not var (url, key))
        {
            return;
        }

        (ReplyStatus, ReplyError) = (string.Empty, string.Empty);
        IsPosting = true;
        NotifyReply();
        var answer = await _api.LinearReply(url, key, new LinearCommentBody(clientId, text, RootId), cancellationToken).ConfigureAwait(true);
        if (_dropped)
        {
            return;   // another issue took the panel over meanwhile
        }

        IsPosting = false;
        if (answer.IsSuccess)
        {
            Answered(answer.Value);
        }
        else
        {
            Refused(answer.Error);
        }

        if (IsUnknown)
        {
            ReplyStatus = Labels.LinearReplyUnknown;   // also after a refused Retry: the first send may still have landed
        }

        NotifyReply();
        _panel.DraftChanged();
    }

    private void Answered(LinearWriteOutcome outcome)
    {
        switch (outcome)
        {
            case LinearCommentPosted posted:
                Reset();
                ReplyStatus = Labels.LinearNotRecorded(posted.Warning) ? Labels.LinearPostedNotRecorded : posted.Slow ? Labels.LinearRepliedSlow : Labels.LinearReplied;
                _panel.Replied(this, posted.Comment);
                _panel.Focus(this, CommentThreadFocus.ReplyButton);
                break;
            case LinearWriteUnknown:
                IsUnknown = true;
                break;
            case LinearWriteRateLimited limited:
                ReplyError = Labels.LinearRateLimited(StatusText.Clock(limited.RetryAfter));
                break;
            default:
                break;
        }
    }

    private void Refused(Error error)
    {
        if (string.Equals(error.Code, "SND-AUTH-002", StringComparison.Ordinal))
        {
            if (!IsUnknown)
            {
                Reset();   // the write was refused (SND-AUTH-002): the reply boxes go, with no banner, and a box nobody can see holds no text
                _panel.CanReply = false;
                return;
            }

            _panel.CanReply = false;   // an unconfirmed reply stays on screen with the refusal: only the owner drops it
        }

        // A reply is a create: with no answer from Sindri the POST may have gone through, and SND-UI-002 can't say it didn't.
        // So it's unknown, the box stays locked, and Retry sends the same client id.
        if (string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            IsUnknown = true;
            return;
        }

        var key = _panel.Target?.Key ?? string.Empty;
        ReplyError = IsUnknown ? Labels.LinearRetryError(error, _panel.Team, key) : Labels.LinearWriteError(error, _panel.Team, key);
    }
}
