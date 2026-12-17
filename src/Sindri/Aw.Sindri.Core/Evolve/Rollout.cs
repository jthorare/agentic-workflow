using System.Diagnostics.CodeAnalysis;

namespace Aw.Sindri.Core.Evolve;

/// <summary>The canary rules for a reviewed toolkit change (issue 5222, plan position 12). Pure: the caller stores each new manifest version.</summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "The rollout writer (a later plan position) calls it; until then only the tests do.")]
internal static class Rollout
{
    /// <summary>Eligible runs before the canary decides.</summary>
    public const int DecideAt = 30;

    /// <summary>How long a low-volume canary runs before the owner reviews it.</summary>
    public static readonly TimeSpan ReviewAfter = TimeSpan.FromDays(30);

    /// <summary>Starts the canary on the owner's approval.</summary>
    /// <param name="manifest">A proposed manifest.</param>
    /// <param name="approvedBy">The owner.</param>
    /// <param name="now">Now.</param>
    /// <returns>The canary manifest, or null without an owner or when the manifest isn't proposed.</returns>
    public static RetirementManifest? Start(RetirementManifest manifest, string? approvedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (manifest.Stage != RolloutStage.Proposed || string.IsNullOrWhiteSpace(approvedBy))
        {
            return null;
        }

        return manifest with
        {
            Version = manifest.Version + 1,
            Stage = RolloutStage.Canary,
            ActiveRevision = manifest.CandidateRevision,
            ApprovedBy = approvedBy.Trim(),
            StartedAt = now,
        };
    }

    /// <summary>The manifest after the canary's latest counts.</summary>
    /// <param name="manifest">The current manifest.</param>
    /// <param name="window">The counts so far.</param>
    /// <param name="now">Now.</param>
    /// <returns>The same manifest when nothing changes (or the canary has no owner on record), else the next version.</returns>
    public static RetirementManifest Next(RetirementManifest manifest, CanaryWindow window, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(window);
        // why: a stored canary with no owner on record was never approved; it must not reach Adopted
        if (manifest.Stage != RolloutStage.Canary || string.IsNullOrWhiteSpace(manifest.ApprovedBy))
        {
            return manifest;
        }

        if (window.SafetyViolation)
        {
            return Move(manifest, RolloutStage.Paused, manifest.PinnedRevision);
        }

        if (window.EligibleRuns >= DecideAt)
        {
            if (window.BaselineRuns <= 0)
            {
                return Move(manifest, RolloutStage.ReviewDue, manifest.ActiveRevision);
            }

            // why: compare rates by cross-multiplying, so 4 of 40 against 6 of 90 needs no rounding
            var worse = (long)window.Corrections * window.BaselineRuns > (long)window.BaselineCorrections * window.EligibleRuns;
            return worse ? Move(manifest, RolloutStage.Reverted, manifest.PinnedRevision) : Move(manifest, RolloutStage.Adopted, manifest.CandidateRevision);
        }

        return now - manifest.StartedAt >= ReviewAfter ? Move(manifest, RolloutStage.ReviewDue, manifest.ActiveRevision) : manifest;
    }

    // why: a revert or pause swaps only the active revision; the fixtures and the pinned graph stay, so the regression cases and the old graph remain
    private static RetirementManifest Move(RetirementManifest manifest, RolloutStage stage, string active) =>
        manifest with { Version = manifest.Version + 1, Stage = stage, ActiveRevision = active };
}
