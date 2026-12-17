namespace Aw.Sindri.Core.Evolve;

/// <summary>Where a reviewed toolkit change stands in its rollout. Kept apart from <see cref="ProposalState"/>, which says where the proposal stands.</summary>
internal enum RolloutStage
{
    /// <summary>Reviewed, waiting for the owner to approve the canary.</summary>
    Proposed,

    /// <summary>Running on the one opted-in repo; runs are being counted.</summary>
    Canary,

    /// <summary>At least 30 eligible runs and the correction rate is no worse than the pinned revision's.</summary>
    Adopted,

    /// <summary>A safety violation stopped it at once; the pinned revision is active again.</summary>
    Paused,

    /// <summary>At 30 eligible runs the correction rate was worse; the pinned revision is active again.</summary>
    Reverted,

    /// <summary>30 days passed with fewer than 30 eligible runs, or no baseline to compare: the owner reviews it, and nothing claims an improvement.</summary>
    ReviewDue,
}
