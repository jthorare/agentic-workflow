namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Trust and proxy-coverage classification attached to an observed workshop resource.</summary>
/// <param name="Tier">Resolved D5 trust tier.</param>
/// <param name="Coverage">Whether the resource is covered by the local proxy or marked <see cref="ResourceCoverage.Uncovered"/>.</param>
/// <param name="Reason">Short plain-text explanation of the classification.</param>
public sealed record ChaosResourceTag(UrlTrustTier Tier, ResourceCoverage Coverage, string Reason);
