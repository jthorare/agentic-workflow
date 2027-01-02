using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>
/// Production entry-point gate for PR babysitter connection-event triggers (<c language="text">pr-babysitter-*</c>):
/// enforces <c language="text">boards.babysitter.allowedReviewers</c> (fail-closed) and card <c language="text">hands_off</c>
/// before <see cref="PollRound"/> starts a babysitter workflow run.
/// </summary>
internal sealed class PollBabysitterGate(IApprovedProfile approved, IViewReader views)
{
    private const string BabysitterPrefix = "pr-babysitter";

    internal async ValueTask<Result<PrBabysitterDecision>> Check(PollGroup group, PollTrigger trigger, PolledEvent polled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(polled);
        if (!IsBabysitterTrigger(group, trigger))
        {
            return new PrBabysitterDecision(Allowed: true, Code: null, Reason: null);
        }

        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        var settings = latest.Value?.Profile.Boards?.Babysitter;
        var card = await FindCard(polled, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        if (card.Value.Ambiguous)
        {
            return new PrBabysitterDecision(Allowed: false, SindriErrors.CardConflict.Code, card.Value.Reason ?? "Multiple board cards match this pull request.");
        }

        var commenter = CommenterOf(polled);
        return PrBabysitterGuard.Evaluate(card.Value.Card, group.Kind.Key, commenter, settings);
    }

    private static bool IsBabysitterTrigger(PollGroup group, PollTrigger trigger) =>
        trigger.Slug.Value.StartsWith(BabysitterPrefix, StringComparison.OrdinalIgnoreCase)
        && (string.Equals(group.Kind.Key, "github.pr.comment", StringComparison.Ordinal)
            || string.Equals(group.Kind.Key, "github.pr.checks", StringComparison.Ordinal)
            || string.Equals(group.Kind.Key, "github.pr.conflict", StringComparison.Ordinal));

    private async ValueTask<Result<(BoardCardRow? Card, bool Ambiguous, string? Reason)>> FindCard(PolledEvent polled, CancellationToken cancellationToken)
    {
        if (!polled.Fields.TryGetValue("repo", out var repo) || !polled.Fields.TryGetValue("number", out var number))
        {
            return (null, false, null);
        }

        if (!BoardPr.TryParse($"{repo}#{number}", out var parsedRepo, out var parsedNum))
        {
            return (null, false, null);
        }

        var pr = BoardPr.Format(parsedRepo, parsedNum);
        var rows = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.PrimaryPr, pr, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        // why: a removed card doesn't make its PR ambiguous; alone, it is still named so the start is refused
        var bound = rows.Value.Any(static r => !r.Removed) ? [.. rows.Value.Where(static r => !r.Removed)] : rows.Value;
        return bound.Count switch
        {
            0 => (null, false, null),
            1 => (bound[0], false, null),
            _ => (null, true, $"Multiple board cards are bound to pull request '{pr}'; refusing automated PR babysitter run."),
        };
    }

    private static string? CommenterOf(PolledEvent polled) =>
        polled.Fields.TryGetValue("commenter", out var commenter) && !string.IsNullOrWhiteSpace(commenter)
            ? commenter
            : polled.Fields.TryGetValue("reviewer", out var reviewer) && !string.IsNullOrWhiteSpace(reviewer)
                ? reviewer
                : null;
}
