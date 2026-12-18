using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Pure guardrail evaluator for the PR babysitter workflow templates (boards spec PR 6):
/// enforces that `hands_off = true` cards skip automation cleanly (`SND-BOARD-003`) and that PR review comments
/// from GitHub logins outside `profile.yaml`'s `boards.babysitter.allowedReviewers` are ignored (fail closed).
/// </summary>
public static class PrBabysitterGuard
{
    /// <summary>Evaluates whether a PR babysitter trigger may run for a card and optional reviewer login.</summary>
    /// <param name="card">The board card bound to the pull request.</param>
    /// <param name="eventKind">Trigger event kind (e.g. `review_comment`, `github.pr.comment`, `github.pr.review_submitted`, `ci_failed`, `merge_conflict`).</param>
    /// <param name="reviewerLogin">GitHub login of the commenter/reviewer when <paramref name="eventKind"/> is a review comment, or null.</param>
    /// <param name="settings">The profile's `boards.babysitter` settings, or null when unset.</param>
    /// <returns>Whether automation is allowed or skipped with code and reason.</returns>
    public static PrBabysitterDecision Evaluate(BoardCardRow card, string eventKind, string? reviewerLogin, BoardBabysitterSettings? settings)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventKind);

        if (card.HandsOff)
        {
            return new PrBabysitterDecision(Allowed: false, SindriErrors.CardHandsOff.Code, $"Card {card.Id.Value} is hands-off; PR babysitter skipped.");
        }

        if (IsReviewComment(eventKind) && settings?.Allows(reviewerLogin) != true)
        {
            var login = string.IsNullOrWhiteSpace(reviewerLogin) ? "(unknown)" : reviewerLogin.Trim();
            return new PrBabysitterDecision(Allowed: false, SindriErrors.BabysitterReviewerNotAllowed.Code, $"Reviewer '{login}' is not in boards.babysitter.allowedReviewers; comment ignored.");
        }

        return new PrBabysitterDecision(Allowed: true);
    }

    private static bool IsReviewComment(string eventKind) =>
        string.Equals(eventKind, "review_comment", StringComparison.OrdinalIgnoreCase)
        || string.Equals(eventKind, "github.pr.comment", StringComparison.OrdinalIgnoreCase)
        || string.Equals(eventKind, "github.pr.review_submitted", StringComparison.OrdinalIgnoreCase);
}
