using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The Start of a card (<see cref="BoardHubViewModel"/>, continued): the wake call starts the card's agent with what was typed in the reply box. It makes no work item and moves no card (issue 6086).</summary>
internal sealed partial class BoardHubViewModel
{
    // the outcomes that say Sindri has the text
    private static readonly string[] _takenOutcomes = ["started", "resumed", "answered", "delivered", "queued"];

    // the refusals after which Sindri holds nothing under the id, whether or not they say so: a used id and a start that is not built
    private static readonly string[] _nothingKept = ["SND-WAKE-005", "SND-WAKE-099"];

    // a start that Sindri may hold, by card: the next press sends the same request, so Sindri starts no second agent
    private readonly Dictionary<string, CardWakeBody> _unsureStarts = new(StringComparer.Ordinal);

    private async Task<Error?> StartCardAsync(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return null;
        }

        var body = StartRequest(card.Id);
        try
        {
            var woke = await _api.WakeCardAgent(url, body, cancellationToken).ConfigureAwait(true);
            if (woke.IsError)
            {
                return StartRefused(card, body, woke.Error);
            }

            Started(card, body, woke.Value);
            await Refresh(url, cancellationToken).ConfigureAwait(true);
            await LoadReplies(cancellationToken).ConfigureAwait(true);
            return null;
        }
        finally
        {
            card.FinishStarting();
            RecomputeStripMetrics();
        }
    }

    private CardWakeBody StartRequest(string card)
    {
        var typed = _replyDrafts.GetValueOrDefault(card, string.Empty).Trim();
        var text = typed.Length > 0 ? typed : Labels.CardStartText;
        return _unsureStarts.TryGetValue(card, out var sent) && string.Equals(sent.Text, text, StringComparison.Ordinal)
            ? sent
            : new CardWakeBody(Guid.NewGuid().ToString("D"), card, text, "owner");
    }

    // why: a refusal may keep the message (SND-WAKE-001), and a lost answer or a store outage says nothing either way, so only a
    // refusal that says nothing was kept ends the id. A card with no way to a repository is also told how to get one.
    private Error StartRefused(BoardCardViewModel card, CardWakeBody body, Error error)
    {
        Keep(body, KeptRefusal.Of(error) != false && !_nothingKept.Contains(error.Code, StringComparer.Ordinal));
        var lacksRepo = string.IsNullOrEmpty(Repo) && card.PrimaryPr.Length == 0;
        return lacksRepo && error.Code.StartsWith("SND-WAKE-", StringComparison.Ordinal) && !Labels.IsStartNotBuilt(error)
            ? error with { Message = error.Message + " " + Labels.CardStartNeedsRepo(card.HasIssue) }
            : error;
    }

    private void Keep(CardWakeBody body, bool unsure)
    {
        if (unsure)
        {
            _unsureStarts[body.Card] = body;
        }
        else
        {
            _ = _unsureStarts.Remove(body.Card);
        }
    }

    private void Started(BoardCardViewModel card, CardWakeBody body, CardWakeResult woke)
    {
        var arrived = _takenOutcomes.Contains(woke.Outcome, StringComparer.Ordinal);
        var cancelled = string.Equals(woke.Outcome, "cancelled", StringComparison.Ordinal);
        Keep(body, !arrived && !cancelled);
        if (cancelled)
        {
            // why: not StartResult, which would take the Start button away
            card.SayStartCancelled();
        }

        var more = string.Join(' ', new[] { BoardText.Clean(woke.Note), BoardText.Clean(woke.Warning) }.Where(static t => t.Length > 0));
        card.StartResult = string.Join(' ', new[] { Labels.CardStartOutcome(woke.Outcome), more }.Where(static t => t.Length > 0));
        if (arrived && string.Equals(_replyDrafts.GetValueOrDefault(body.Card, string.Empty).Trim(), body.Text, StringComparison.Ordinal))
        {
            _replyDrafts[body.Card] = string.Empty;
            AimOf(body.Card).Types(typed: false);
            ReplyChanged();
        }
    }
}
