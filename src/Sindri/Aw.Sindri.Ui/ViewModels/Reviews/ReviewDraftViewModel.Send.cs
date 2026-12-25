using Aw.Kernel;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The send of a draft (<see cref="ReviewDraftViewModel"/>, continued): one id until GitHub answers, so an interrupted send never posts twice.</summary>
internal sealed partial class ReviewDraftViewModel
{
    private const int MaxTries = 5;

    private readonly List<ReviewSend> _tries = [];   // what was sent under one id and had no answer
    private bool _fresh;   // the send on its way holds something no earlier try did

    /// <summary>The review to send; null, with the reason in <see cref="Outcome"/>, when it can't go.</summary>
    internal ReviewSend? Begin(string verdict, string head)
    {
        var comments = _comments.Where(static c => c.IsWritten).Select(static c => new ReviewCommentSend(c.Path, c.Line, c.Body)).ToList();
        var body = string.IsNullOrWhiteSpace(Body) ? null : Body;
        if (Refusal(verdict, body, comments.Count) is { } refusal)
        {
            Outcome = refusal;
            return null;
        }

        var send = new ReviewSend(verdict, head, _tries is [var first, ..] ? first.Send : Guid.NewGuid().ToString("D"), body, comments);
        _fresh = !_tries.Exists(t => SameContent(t, send));
        if (_fresh)
        {
            if (_tries.Count == MaxTries)
            {
                _tries.RemoveAt(1);   // why: the first try is the likeliest to have arrived
            }

            _tries.Add(send);
        }

        Outcome = string.Empty;
        return send;
    }

    private string? Refusal(string verdict, string? body, int comments)
    {
        if (HasAdrift)
        {
            return Labels.ReviewAdrift;
        }

        if (_noDiff && comments > 0)
        {
            return Labels.ReviewDiffUnread;
        }

        return body is null && comments == 0 && !string.Equals(verdict, "approve", StringComparison.Ordinal) ? Labels.ReviewNothingToSend : null;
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
        var already = string.Equals(outcome, "already-sent", StringComparison.Ordinal);
        var held = string.Equals(outcome, "sent", StringComparison.Ordinal) || (already && !_fresh);
        if (held || already)
        {
            Clear(held ? send : InEveryTry(send));
        }

        _tries.Clear();   // every answer says whether this id was posted, so it is used up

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

        // one draft comment per sent one, the one on its line first: a newer read may have moved it since
        foreach (var sent in send.Comments)
        {
            var same = _comments.FindAll(c => SameComment(new ReviewCommentSend(c.Path, c.Line, c.Body), sent));
            if ((same.Find(c => c.Line == sent.Line) ?? (same is [var any, ..] ? any : null)) is { } held)
            {
                Remove(held);
            }
        }
    }

    // why: GitHub has one of the tries and nobody knows which, so only what all of them held is surely there
    private ReviewSend InEveryTry(ReviewSend send)
    {
        var kept = new List<ReviewCommentSend>();
        foreach (var comment in send.Comments)
        {
            var already = kept.Count(k => SameComment(k, comment));
            if (_tries.TrueForAll(t => t.Comments.Count(x => SameComment(x, comment)) > already))
            {
                kept.Add(comment);
            }
        }

        return send with { Body = _tries.TrueForAll(t => string.Equals(t.Body, send.Body, StringComparison.Ordinal)) ? send.Body : null, Comments = kept };
    }

    private static bool SameContent(ReviewSend a, ReviewSend b) =>
        string.Equals(a.Verdict, b.Verdict, StringComparison.Ordinal) && string.Equals(a.Head, b.Head, StringComparison.Ordinal) && string.Equals(a.Body, b.Body, StringComparison.Ordinal)
        && a.Comments.Count == b.Comments.Count && a.Comments.Zip(b.Comments).All(static c => SameComment(c.First, c.Second));

    private static bool SameComment(ReviewCommentSend a, ReviewCommentSend b) => string.Equals(a.Path, b.Path, StringComparison.Ordinal) && string.Equals(a.Body, b.Body, StringComparison.Ordinal);
}
