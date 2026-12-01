namespace Aw.Meta.Core.HookCosts;

/// <summary>The lines a read left out, by reason.</summary>
/// <param name="CutOff">Last lines with no line end: a write cut short.</param>
/// <param name="Oversize">Lines over 4 KiB.</param>
/// <param name="Invalid">Lines that are not a version 1 record, or whose ts is no date (under 0, or past the year 9999).</param>
public sealed record HookCostSkips(int CutOff, int Oversize, int Invalid)
{
    /// <summary>No line left out.</summary>
    public static HookCostSkips None { get; } = new(0, 0, 0);

    /// <summary>How many lines were left out.</summary>
    public int Total => CutOff + Oversize + Invalid;

    /// <summary>The sum of two counts.</summary>
    /// <param name="other">The other count.</param>
    /// <returns>The sum.</returns>
    public HookCostSkips Plus(HookCostSkips other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new HookCostSkips(CutOff + other.CutOff, Oversize + other.Oversize, Invalid + other.Invalid);
    }
}
