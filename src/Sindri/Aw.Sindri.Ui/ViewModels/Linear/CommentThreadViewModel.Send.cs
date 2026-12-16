using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Linear;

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

        Unknown = false;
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

        NotifyReply();
        _panel.DraftChanged();
    }

    private void Answered(LinearWriteOutcome outcome)
    {
        switch (outcome)
        {
            case LinearCommentPosted posted:
                Reset();
                ReplyStatus = posted.Slow ? Labels.LinearRepliedSlow : Labels.LinearReplied;
                _panel.Replied(this, posted.Comment);
                _panel.Focus(this, CommentThreadFocus.ReplyButton);
                break;
            case LinearWriteUnknown:
                Unknown = true;
                ReplyStatus = Labels.LinearReplyUnknown;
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
            Reset();   // a session may not write: the reply boxes go, with no banner, and a box nobody can see holds no text
            _panel.CanReply = false;
            return;
        }

        // A reply is a create: with no answer from Sindri the POST may have gone through, and SND-UI-002 can't say it didn't.
        // So it's unknown, the box stays locked, and Retry sends the same client id.
        if (string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            Unknown = true;
            ReplyStatus = Labels.LinearReplyUnknown;
            return;
        }

        ReplyError = Labels.LinearWriteError(error, _panel.Team, _panel.Target?.Key ?? string.Empty);
    }
}
