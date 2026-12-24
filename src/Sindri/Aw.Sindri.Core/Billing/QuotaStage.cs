namespace Aw.Sindri.Core.Billing;

/// <summary>The three stages a launch moves through, cheapest first. Extra usage (paid beyond the subscription) is strictly last.</summary>
public enum QuotaStage
{
    /// <summary>The primary provider's included allotment, below the soft cap.</summary>
    IncludedPrimary = 1,

    /// <summary>A cheaper eligible tier, or the secondary provider's included allotment.</summary>
    CheaperOrSecondary = 2,

    /// <summary>Extra usage: paid, and only after the owner chose it.</summary>
    ExtraUsage = 3,
}
