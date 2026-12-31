using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// Guardrails for the PR babysitter workflow templates (`pr-babysitter-{checks,reviews,conflicts}.yaml` -> `pr-babysitter-core.yaml`, PR 6):
/// refuses a removed card, enforces `hands_off` bypass and fail-closed `boards.babysitter.allowedReviewers` filtering on review comments.
/// </summary>
public static class PrBabysitterGuard
{
    /// <summary>Evaluates whether PR babysitter automation may dispatch for <paramref name="card"/> and <paramref name="eventKind"/>.</summary>
    /// <param name="card">The target board card, or null if no card is bound to the PR yet.</param>
    /// <param name="eventKind">The PR event kind (`ci_failed`, `review_comment`, `merge_conflict`, `github.pr.comment`, etc.).</param>
    /// <param name="reviewerLogin">GitHub commenter login for review comment events; ignored for CI/conflict events.</param>
    /// <param name="settings">The `boards.babysitter` profile settings; null fails closed on review comments.</param>
    /// <returns>Allowed or refused with error code (`SND-BOARD-003` or `SND-BOARD-007`).</returns>
    public static PrBabysitterDecision Evaluate(BoardCardRow? card, string eventKind, string? reviewerLogin, BoardBabysitterSettings? settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventKind);
        if (card is { Removed: true })
        {
            return new(Allowed: false, SindriErrors.CardHandsOff.Code, $"Card {card.Id.Value} was removed from its board; PR babysitter skipped.");
        }

        if (card is { HandsOff: true })
        {
            return new(Allowed: false, SindriErrors.CardHandsOff.Code, $"Card {card.Id.Value} is hands-off; PR babysitter skipped.");
        }

        var requiresAllowlist = string.Equals(eventKind, "review_comment", StringComparison.OrdinalIgnoreCase)
            || string.Equals(eventKind, "github.pr.comment", StringComparison.OrdinalIgnoreCase);
        if (requiresAllowlist && (settings is null || !settings.Allows(reviewerLogin)))
        {
            var who = string.IsNullOrWhiteSpace(reviewerLogin) ? "<unknown>" : reviewerLogin.Trim();
            return new(Allowed: false, SindriErrors.BabysitterReviewerNotAllowed.Code, $"Commenter '{who}' is not in boards.babysitter.allowedReviewers; ignored.");
        }

        return new(Allowed: true, Code: null, Reason: null);
    }
}
