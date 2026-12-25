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
        var comments = _comments.Where(static c => c.IsWritten).Select(static c => new ReviewCommentSend(c.Path, c.Line, c.Body)).ToList();
        var body = string.IsNullOrWhiteSpace(Body) ? null : Body;
        if (HasAdrift || (body is null && comments.Count == 0 && !string.Equals(verdict, "approve", StringComparison.Ordinal)))
        {
            Outcome = HasAdrift ? Labels.ReviewAdrift : Labels.ReviewNothingToSend;
            return null;
        }

        var send = new ReviewSend(verdict, head, _send ?? Guid.NewGuid().ToString("D"), body, comments);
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
        Touch();
        return !string.Equals(outcome, "line-refused", StringComparison.Ordinal);
    }

    private static string Words(string outcome, bool held) => outcome switch
    {
        "sent" => Labels.ReviewSentText,
        "already-sent" => held ? Labels.ReviewAlreadySent : Labels.ReviewSentEarlier,
        "moved" => Labels.ReviewMoved,
        _ => Labels.ReviewLineRefused,
    };

    // Takes out what GitHub has now; words typed while the send was on its way stay.
    private void Clear(ReviewSend send)
    {
        if (string.Equals(Body, send.Body, StringComparison.Ordinal))
        {
            Body = string.Empty;
        }

        foreach (var comment in _comments.Where(c => send.Comments.Contains(new ReviewCommentSend(c.Path, c.Line, c.Body))).ToList())
        {
            Remove(comment);
        }
    }

    private static string Held(ReviewSend send) =>
        string.Join('\u001f', send.Comments.SelectMany(static c => new[] { c.Path, c.Line.ToString(System.Globalization.CultureInfo.InvariantCulture), c.Body }).Prepend(send.Body ?? string.Empty).Prepend(send.Verdict));
}
