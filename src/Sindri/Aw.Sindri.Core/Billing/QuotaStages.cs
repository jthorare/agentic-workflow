using Aw.Kernel;

namespace Aw.Sindri.Core.Billing;

/// <summary>Picks the <see cref="QuotaStage"/> from what the usage readers say. A reader that can't say is an error, never a reason to pay.</summary>
public static class QuotaStages
{
    /// <summary>The default soft cap: 80 percent of an included allotment.</summary>
    public const double DefaultSoftCap = 0.80;

    /// <summary>Chooses the stage.</summary>
    /// <param name="primaryUsed">The primary provider's used fraction of its allotment (0 to 1 and above), or null when the reader can't say.</param>
    /// <param name="cheaperTierAvailable">Whether a cheaper tier of the primary provider may run this work.</param>
    /// <param name="secondary">Whether a secondary provider exists, and its used fraction (null inside the tuple: unreadable); null when there is none.</param>
    /// <param name="softCap">The fraction at which an allotment counts as used up.</param>
    /// <returns>The stage the usage calls for (extra usage still needs the owner's grant before anything is spent), or SND-QUOTA-002 when a reader the choice needs can't say (fail closed: the caller waits or pauses).</returns>
    public static Result<QuotaStage> Choose(double? primaryUsed, bool cheaperTierAvailable, (double? Used, bool Present)? secondary, double softCap = DefaultSoftCap)
    {
        softCap = Fraction(softCap);

        if (primaryUsed is not { } used || double.IsNaN(used))
        {
            return SindriErrors.QuotaUnknown.With("The primary provider's usage can't be read.");
        }

        if (used < softCap)
        {
            return QuotaStage.IncludedPrimary;
        }

        if (cheaperTierAvailable)
        {
            return QuotaStage.CheaperOrSecondary;
        }

        if (secondary is not { Present: true } other)
        {
            return QuotaStage.ExtraUsage;
        }

        return other.Used is not { } otherUsed || double.IsNaN(otherUsed)
            ? SindriErrors.QuotaUnknown.With("The secondary provider's usage can't be read.")
            : otherUsed < softCap ? QuotaStage.CheaperOrSecondary : QuotaStage.ExtraUsage;
    }

    // An unreadable soft cap must not jump the choice to a paid stage: anything but a fraction above 0 and up to 1 is the default.
    private static double Fraction(double softCap) => double.IsNaN(softCap) || softCap is <= 0 or > 1 ? DefaultSoftCap : softCap;
}
