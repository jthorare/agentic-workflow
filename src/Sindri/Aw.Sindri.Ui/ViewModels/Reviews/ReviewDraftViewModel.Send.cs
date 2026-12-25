using Aw.Kernel;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The send of a draft (<see cref="ReviewDraftViewModel"/>, continued): one id until GitHub answers, so an interrupted send never posts twice.</summary>
internal sealed partial class ReviewDraftViewModel
{
    private string? _send;
    private string? _sent;   // what the first try under _send held

    /// <summary>The review to send; null, with the reason in <see cref="Outcome"/>, when it can't go.</summary>
    internal ReviewSend? Begin(string verdict, string head)
    {
        var body = string.IsNullOrWhiteSpace(Body) ? null : Body;
        if (body is null && !string.Equals(verdict, "approve", StringComparison.Ordinal))
        {
            Outcome = Labels.ReviewNothingToSend;
            return null;
        }

        var send = new ReviewSend(verdict, head, _send ?? Guid.NewGuid().ToString("D"), body, []);
        if (_send is null)
        {
            (_send, _sent) = (send.Send, Held(send));
        }

        Outcome = string.Empty;
        return send;
    }

    /// <summary>Takes the answer of <paramref name="send"/>; true when the page should be read again.</summary>
    internal bool Answered(ReviewSend send, Result<ReviewSent> answer)
    {
        if (answer.IsError)
        {
            Outcome = Labels.ReviewNotSent(answer.Error.Message);
            return false;
        }

        var outcome = answer.Value.Outcome;
        var held = string.Equals(outcome, "sent", StringComparison.Ordinal) || (string.Equals(outcome, "already-sent", StringComparison.Ordinal) && string.Equals(_sent, Held(send), StringComparison.Ordinal));
        (_send, _sent) = (null, null);   // every answer says whether this id was posted, so it is used up
        if (held)
        {
            Clear(send);
        }

        Outcome = Words(outcome, held);
        Changed?.Invoke(this, EventArgs.Empty);
        return !string.Equals(outcome, "line-refused", StringComparison.Ordinal);
    }

    private static string Words(string outcome, bool held) => outcome switch
    {
        "sent" => Labels.ReviewSentText,
        "already-sent" => held ? Labels.ReviewAlreadySent : Labels.ReviewSentEarlier,
        "moved" => Labels.ReviewMoved,
        _ => Labels.ReviewLineRefused,
    };

    // Takes out what GitHub has now; text typed while the send was on its way stays.
    private void Clear(ReviewSend send)
    {
        if (string.Equals(Body, send.Body, StringComparison.Ordinal))
        {
            Body = string.Empty;
        }
    }

    private static string Held(ReviewSend send) => send.Verdict + "\u001f" + send.Body;
}
