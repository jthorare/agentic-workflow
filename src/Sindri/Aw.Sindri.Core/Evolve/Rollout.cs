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
    public static RetirementManifest? Start(RetirementManifest manifest, string? approvedBy, DateTimeOffset now) => throw new NotSupportedException();

    /// <summary>The manifest after the canary's latest counts.</summary>
    /// <param name="manifest">The current manifest.</param>
    /// <param name="window">The counts so far.</param>
    /// <param name="now">Now.</param>
    /// <returns>The same manifest when nothing changes, else the next version.</returns>
    public static RetirementManifest Next(RetirementManifest manifest, CanaryWindow window, DateTimeOffset now) => throw new NotSupportedException();
}
