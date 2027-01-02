using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The question the card's run waits on (<see cref="BoardHubViewModel"/>, continued): its text, what was seen, and one answer per choice (issue 5813).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>True when a reply would answer a question of the card's run.</summary>
    public bool HasReplyQuestion => _replyDetail?.Reply is { } reply && string.Equals(reply.Availability, "ready", StringComparison.Ordinal) && string.Equals(reply.Route, "question", StringComparison.Ordinal);

    /// <summary>The question.</summary>
    public string ReplyQuestionText => HasReplyQuestion ? BoardText.CleanLines(_replyDetail?.Reply?.Question ?? string.Empty) : string.Empty;

    /// <summary>What was seen that led to the question.</summary>
    public string ReplyObservedText => HasReplyQuestion ? BoardText.Clean(_replyDetail?.Reply?.Observed ?? string.Empty) : string.Empty;

    /// <summary>True when there is something seen to show.</summary>
    public bool HasReplyObserved => ReplyObservedText.Length > 0;

    /// <summary>One per answer the question takes; empty when it takes any text.</summary>
    public IReadOnlyList<CardReplyChoice> ReplyChoices
    {
        get
        {
            var now = HasReplyQuestion && _replyDetail?.Reply is { Choices: { } choices } reply
                ? CardReplyChoice.Of(choices, reply.Recommended, !_replySending)
                : [];
            // why: the card is read again often, and a new list draws new buttons, which drops the focus a person put on one. Another
            // question with the same answers does get new ones, or Enter on a focused button would answer it unread
            var about = (_replyDetail?.Reply?.Target, _replyDetail?.Reply?.Question);
            if (about != _choicesAbout || !now.SequenceEqual(field))
            {
                (field, _choicesAbout) = (now, about);
            }

            return field;
        }
    } = [];

    private (string? Target, string? Question) _choicesAbout;

    /// <summary>True when the reply box is offered: a card with choices is answered by its buttons alone.</summary>
    public bool ShowReplyInput => ReplyChoices.Count == 0 || _replyDetail?.Reply?.FreeText == true;

    /// <summary>True when an uncertain send, or what became of its release, has no box to show in, as under a live terminal (#5956).</summary>
    public bool ShowReleaseRow => (IsReplyUncertain || ReleaseSaid is not null) && !(ShowReply && ShowReplyInput);

    /// <summary>What became of the release, else the server's words about the uncertain send.</summary>
    public string ReleaseText => ReleaseSaid ?? BoardText.Clean(_replyDetail?.Reply?.Reason ?? string.Empty);

    private (string Pending, string Note)? _released;

    // the note about the last release, for as long as it is still the card's note and no other send is uncertain
    private string? ReleaseSaid =>
        _released is { } said && string.Equals(said.Note, ReplyNote, StringComparison.Ordinal)
            && (!CanReleaseReply || string.Equals(said.Pending, _replyDetail?.Reply?.PendingReplyId, StringComparison.Ordinal))
            ? said.Note
            : null;

    private void NoteRelease(string pending, Result<CardReplyResult> released)
    {
        if (released.IsError)
        {
            (ReplyNote, _noteAbout) = (BoardText.Clean(released.Error.Message), null);
        }
        else
        {
            (ReplyNote, _noteAbout) = ("Released. Check the history before sending again.", (_replyDetail?.Reply?.Target, SelectedCard?.LatestRunId));
        }

        _released = (pending, ReplyNote);
    }

    /// <summary>Answers the question with one of its choices.</summary>
    internal async Task ChooseReply(CardReplyChoice choice, CancellationToken cancellationToken)
    {
        if (!_replySending && ReplyChoices.Any(c => string.Equals(c.Value, choice.Value, StringComparison.Ordinal)))
        {
            await Deliver(choice.Value, chosen: true, cancellationToken).ConfigureAwait(true);
        }
    }
}
