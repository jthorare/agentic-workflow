using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The answer box under the Card Detail Panel, for a card or a question with no live terminal (<see cref="BoardHubViewModel"/>, continued). A send is never retried by the app.</summary>
internal sealed partial class BoardHubViewModel
{
    private const string LoadFailed = "Couldn't load replies: ";

    private readonly Dictionary<string, string> _replyDrafts = new(StringComparer.Ordinal);
    private CardReplyDetailView? _replyDetail;
    private string? _replyCard;
    private bool _replySending;
    private (string? Question, string? Run)? _noteAbout;

    private string ReplyNote { get; set; } = string.Empty;

    // only a stored card has somewhere durable to reply
    private bool IsStoredCard => SelectedCard is { Id: var id } && id.StartsWith("crd_", StringComparison.Ordinal);

    // why: only a decision whose buttons answer the very question asked takes the box away; any other leaves both
    private bool DecisionAnswersTheQuestion => HasReplyQuestion && _replyDetail?.Reply is { } reply && Decision.Answers(reply.Run, reply.Node);

    // the run's question, when no terminal can answer it: asked outside one, or its agent is gone (issue 5956)
    private bool QuestionNeedsBox => HasReplyQuestion && (_replyDetail?.Reply?.InTerminal == false || !HasLiveTerminal);

    // an agent that takes text and has no terminal here, a send to be released, or words the person has not sent
    private bool UnshownAgentNeedsBox => !HasLiveTerminal && (CanReleaseReply || ReplyNote.Length > 0 || (_replyCard is { } card && HasDraft(card))
        || Takes(_replyDetail?.Reply?.Availability));

    private static bool Takes(string? availability) => string.Equals(availability, "ready", StringComparison.Ordinal) || string.Equals(availability, "busy", StringComparison.Ordinal);

    /// <summary>True when the box is offered: a run's question no terminal answers, or a card's agent with no terminal to type into. A card without an agent has none (issue 6774).</summary>
    public bool ShowReply => IsStoredCard && !DecisionAnswersTheQuestion && (QuestionNeedsBox || UnshownAgentNeedsBox);

    /// <summary>The text being written, kept per card.</summary>
    public string ReplyDraft
    {
        get => _replyCard is { } card ? _replyDrafts.GetValueOrDefault(card, string.Empty) : string.Empty;
        set
        {
            if (_replyCard is { } card && !string.Equals(ReplyDraft, value, StringComparison.Ordinal))
            {
                _replyDrafts[card] = value;
                AimOf(card).Types(HasDraft(card));
                _choice = default;
                Changed(nameof(ReplyDraft), nameof(CanSendReply), nameof(ReplyStatusText));
            }
        }
    }

    /// <summary>Delivered replies, oldest first.</summary>
    public string ReplyHistoryText => string.Join(Environment.NewLine, (_replyDetail?.Replies ?? []).Reverse().Select(static r => string.Create(CultureInfo.InvariantCulture,
        $"{r.At.ToLocalTime():HH:mm}  {(r.Caller.StartsWith("human", StringComparison.Ordinal) ? "You" : BoardText.Clean(r.Caller))}: {BoardText.Clean(r.Text)}")));

    /// <summary>True when there is history to show.</summary>
    public bool HasReplyHistory => !HasLiveTerminal && _replyDetail?.Replies is { Count: > 0 };

    /// <summary>The replies that wait for the card's agent, in the order they go in.</summary>
    public IReadOnlyList<CardReplyWaitingRow> WaitingReplies => [.. (_replyDetail?.Reply?.Waiting ?? []).Select(static w => new CardReplyWaitingRow(w.ReplyId,
        SentBy(w.From) + ": " + BoardText.Clean(w.Text), BoardText.Clean(w.Note)))];

    /// <summary>True when a reply waits.</summary>
    public bool HasWaitingReplies => _replyDetail?.Reply?.Waiting is { Count: > 0 };

    private static string SentBy(string from) => from switch
    {
        "owner" => "You",
        "phone" => "You, from your phone",
        _ => BoardText.Clean(from),
    };

    private bool CanReach => _replyDetail?.Reply is { } reply && (reply.CanWait || string.Equals(reply.Availability, "ready", StringComparison.Ordinal));

    /// <summary>Where the reply goes, or why it cannot.</summary>
    public string ReplyStatusText => ReplyWarning ?? _replyDetail?.Reply switch
    {
        null => "Checking destination…",
        { Route: var route, Availability: var availability } when string.Equals(availability, "ready", StringComparison.Ordinal) && string.Equals(route, "question", StringComparison.Ordinal) => "Answers the run's question.",
        { Availability: var availability } when string.Equals(availability, "ready", StringComparison.Ordinal) => "Goes to the live agent terminal (one line).",
        { Availability: "busy" } => "Another reply is sending.",
        { CanWait: true } => "The agent isn't running. Your message waits until it runs again.",
        var state => BoardText.Clean(state.Reason ?? "No destination."),
    };

    /// <summary>True when Send may run.</summary>
    public bool CanSendReply => !_replySending && ShowReplyInput && CanReach && !string.IsNullOrWhiteSpace(ReplyDraft);

    /// <summary>True when an uncertain send waits for someone to check the conversation.</summary>
    public bool CanReleaseReply => !_replySending && string.Equals(_replyDetail?.Reply?.Availability, "uncertain", StringComparison.Ordinal) && _replyDetail?.Reply?.PendingReplyId is not null;

    /// <summary>Reads the selected card's replies and destination.</summary>
    internal async Task LoadReplies(CancellationToken cancellationToken)
    {
        var card = IsStoredCard ? SelectedCard?.Id : null;
        if (!string.Equals(card, _replyCard, StringComparison.Ordinal))
        {
            (_replyCard, _replyDetail, ReplyNote, _noteAbout, _choice) = (card, null, string.Empty, null, default);
            ReplyChanged();
        }

        if (card is null || _url is not { } api)
        {
            return;
        }

        var read = await _api.GetCardReplies(api, card, cancellationToken).ConfigureAwait(true);
        if (!string.Equals(card, _replyCard, StringComparison.Ordinal))
        {
            return;
        }

        if (read.IsError)
        {
            (ReplyNote, _noteAbout) = (LoadFailed + BoardText.Clean(read.Error.Message), (null, SelectedCard?.LatestRunId));
        }
        else
        {
            _replyDetail = read.Value;
            DropLoadFailure();
            AimOf(card).Shows(ReplyDestination, HasDraft(card));
            DropStaleNote();
        }

        ReplyChanged();
    }

    /// <summary>Sends the draft once.</summary>
    internal async Task SendReply(CancellationToken cancellationToken)
    {
        if (CanSendReply && !AcceptsAnother())
        {
            await Deliver(ReplyDraft, chosen: false, cancellationToken).ConfigureAwait(true);
        }
    }

    // one send of a typed reply or a chosen answer
    private async Task Deliver(string text, bool chosen, CancellationToken cancellationToken)
    {
        if (_url is not { } api || _replyCard is not { } card || _replyDetail is not { Card: { } version, Reply.Target: { } target })
        {
            return;
        }

        var run = SelectedCard?.LatestRunId;
        AimOf(card).Sends();
        _choice = (chosen, target);
        (_replySending, ReplyNote, _noteAbout) = (true, "Sending…", null);
        ReplyChanged();
        var sent = await _api.ReplyToCard(api, card, new CardReplyBody(Guid.NewGuid().ToString("D"), text, version.Version, target, ["queued"]), cancellationToken).ConfigureAwait(true);
        _replySending = false;
        var (note, arrived) = Settle(sent, card, text);
        await LoadReplies(cancellationToken).ConfigureAwait(true);
        if (string.Equals(card, _replyCard, StringComparison.Ordinal))
        {
            (ReplyNote, _noteAbout) = (note, arrived ? (target, run) : null);
            _choice = (chosen, ReplyDestination);
            DropStaleNote();   // the next question may be open already
        }

        ReplyChanged();
    }

    // why: the note about a failed load is not true after a good one, and it would hide the ask for a second press
    private void DropLoadFailure()
    {
        if (ReplyNote.StartsWith(LoadFailed, StringComparison.Ordinal))
        {
            (ReplyNote, _noteAbout) = (string.Empty, null);
        }
    }

    // why: a note about an answer that arrived ends with its question (issue 5916). A send that failed or may not have arrived has no
    // _noteAbout, so it stays until the person sends, releases or opens another card.
    private void DropStaleNote()
    {
        if (_noteAbout is not { } about)
        {
            return;
        }

        var asksAnother = HasReplyQuestion && !string.Equals(_replyDetail?.Reply?.Target, about.Question, StringComparison.Ordinal);
        if (asksAnother || !string.Equals(SelectedCard?.LatestRunId, about.Run, StringComparison.Ordinal))
        {
            (ReplyNote, _noteAbout) = (string.Empty, null);
        }
    }

    // what to say about one send, and whether it arrived; a sent draft is cleared unless it changed meanwhile
    private (string Note, bool Arrived) Settle(Result<CardReplyResult> sent, string card, string text)
    {
        if (sent.IsError)
        {
            return (BoardText.Clean(sent.Error.Message), false);
        }

        var (note, kept) = OutcomeNote(sent.Value.Outcome);
        if (!kept)
        {
            return (note, false);
        }

        if (string.Equals(_replyDrafts.GetValueOrDefault(card), text, StringComparison.Ordinal))
        {
            _replyDrafts[card] = string.Empty;
            AimOf(card).Types(typed: false);
        }

        return (note, true);
    }

    // the sentence for one outcome, and whether the reply is out of the person's hands, so that the box is emptied
    private static (string Note, bool Kept) OutcomeNote(string outcome) => outcome switch
    {
        "delivered" => ("Reply delivered.", true),
        "sent" => ("Reply sent. Check the agent's conversation to see that it arrived.", true),
        "queued" => (WaitsNote, true),
        "cancelled" => ("That message was taken back.", false),
        _ => ("Reply may not have been submitted. Check the agent's terminal.", false),
    };

    /// <summary>Frees an uncertain send after the person checked the conversation. Nothing is sent.</summary>
    internal async Task ReleaseReply(CancellationToken cancellationToken)
    {
        if (!CanReleaseReply || _url is not { } api || _replyCard is not { } card || _replyDetail?.Reply?.PendingReplyId is not { } pending)
        {
            return;
        }

        (_replySending, _choice) = (true, default);
        ReplyChanged();
        var released = await _api.ReleaseCardReply(api, card, new CardReplyReleaseBody(pending), cancellationToken).ConfigureAwait(true);
        _replySending = false;
        if (!released.IsError)
        {
            _ = _unsureStarts.Remove(card);   // released: the next Start is a new request
        }

        await LoadReplies(cancellationToken).ConfigureAwait(true);
        NoteRelease(released);
        ReplyChanged();
    }

    private void NoteRelease(Result<CardReplyResult> released)
    {
        if (released.IsError)
        {
            (ReplyNote, _noteAbout) = (BoardText.Clean(released.Error.Message), null);
            return;
        }

        (ReplyNote, _noteAbout) = ("Released. Check the history before sending again.", (_replyDetail?.Reply?.Target, SelectedCard?.LatestRunId));
    }

    private const string WaitsNote = "Your message waits until the agent ends its turn. You can take it back.";

    // why: a delivery changes nothing the board is drawn from, so a board read that finds it unchanged reads no replies (#6030)
    private async Task ReadWaiting(CancellationToken cancellationToken)
    {
        await LoadReplies(cancellationToken).ConfigureAwait(true);
        if (!HasWaitingReplies && string.Equals(ReplyNote, WaitsNote, StringComparison.Ordinal))
        {
            (ReplyNote, _noteAbout) = (string.Empty, null);
            ReplyChanged();
        }
    }

    /// <summary>Takes back a reply that still waits.</summary>
    internal async Task TakeBackReply(CardReplyWaitingRow row, CancellationToken cancellationToken)
    {
        if (_url is not { } api || _replyCard is null)
        {
            return;
        }

        var card = _replyCard;
        var taken = await _api.CancelCardWake(api, new CardWakeCancelBody(row.ReplyId), cancellationToken).ConfigureAwait(true);
        // why: the text comes back to the box it was typed in, unless the person has written something else since
        if (taken.IsSuccess && taken.Value.Text is { } text && string.Equals(card, _replyCard, StringComparison.Ordinal) && string.IsNullOrEmpty(ReplyDraft))
        {
            ReplyDraft = text;
        }

        await LoadReplies(cancellationToken).ConfigureAwait(true);
        (ReplyNote, _noteAbout) = (taken.IsError ? BoardText.Clean(taken.Error.Message) : "That message was taken back.", null);
        ReplyChanged();
    }

    private void ReplyChanged()
    {
        DropSeenStarts();
        StopWaitingIfEnded();
        AttachSeated();
        RailChanged();
        Changed(nameof(WaitingReplies), nameof(HasWaitingReplies), nameof(ShowReply), nameof(ReplyDraft), nameof(ReplyHistoryText), nameof(HasReplyHistory), nameof(ReplyStatusText), nameof(CanSendReply), nameof(CanReleaseReply),
        nameof(HasReplyQuestion), nameof(ReplyQuestionText), nameof(ReplyObservedText), nameof(HasReplyObserved), nameof(ReplyChoices), nameof(ShowReplyInput));
    }
}
