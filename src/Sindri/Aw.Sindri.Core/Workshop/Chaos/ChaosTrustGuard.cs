using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>
/// Enforces the D5 URL trust boundary: refuses write/mutation chaos rules on <see cref="UrlTrustTier.Foreign"/> and
/// <see cref="UrlTrustTier.Preview"/> origins using a fail-closed read-only allowlist, and tags resources outside
/// local proxy coverage as <see cref="ResourceCoverage.Uncovered"/>.
/// </summary>
public static class ChaosTrustGuard
{
    private const int MaxDuplicateCount = 16;
    private static readonly string[] _safeReadOnlyMethods = ["GET", "HEAD", "OPTIONS"];

    /// <summary>Returns true when <paramref name="method"/> is not in the safe read-only allowlist (GET, HEAD, OPTIONS).</summary>
    /// <param name="method">HTTP or transport method name.</param>
    /// <returns>True when the method is mutating, wildcard, or unknown (fail-closed).</returns>
    public static bool IsWriteOrWildcardMethod(string? method)
    {
        var trimmed = method?.Trim() ?? string.Empty;
        return trimmed.Length == 0
            || !_safeReadOnlyMethods.Contains(trimmed, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Validates that <paramref name="rule"/> is structurally sound and permitted under <paramref name="tier"/>.</summary>
    /// <param name="tier">Origin trust tier.</param>
    /// <param name="rule">Rule to evaluate.</param>
    /// <returns>The accepted rule, or an expected <see cref="Error"/> when refused.</returns>
    public static Result<ChaosRule> CheckRule(UrlTrustTier tier, ChaosRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var structureError = ValidateStructure(rule);
        if (structureError is not null)
        {
            return structureError;
        }

        if (tier == UrlTrustTier.Owned)
        {
            return rule;
        }

        if (rule.Action == ChaosAction.Duplicate || IsWriteOrWildcardMethod(rule.Method))
        {
            var methodLabel = string.IsNullOrWhiteSpace(rule.Method) ? "*" : rule.Method.Trim();
            return ChaosErrors.TrustRefused.With(
                $"Refused {rule.Action} rule on {tier} origin for method '{methodLabel}'. Only read-only rules are permitted outside Owned origins.");
        }

        return rule;
    }

    /// <summary>Classifies an observed resource's trust tier and tags bypassed or foreign traffic as <see cref="ResourceCoverage.Uncovered"/>.</summary>
    /// <param name="origin">Target resource URI.</param>
    /// <param name="policy">Active trust policy.</param>
    /// <param name="routedThroughProxy">True when the request passed through the workshop chaos proxy.</param>
    /// <returns>The resource trust and coverage tag.</returns>
    public static ChaosResourceTag TagResource(Uri? origin, TrustPolicy policy, bool routedThroughProxy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        var tier = policy.Classify(origin);
        if (!routedThroughProxy)
        {
            return new ChaosResourceTag(tier, ResourceCoverage.Uncovered, "Resource bypassed the local chaos proxy.");
        }

        return tier == UrlTrustTier.Foreign
            ? new ChaosResourceTag(tier, ResourceCoverage.Uncovered, "Foreign origin is outside owned proxy coverage.")
            : new ChaosResourceTag(tier, ResourceCoverage.Covered, "Resource routed through the workshop chaos proxy.");
    }

    private static Error? ValidateStructure(ChaosRule rule)
    {
        if (!rule.Id.IsInitialized())
        {
            return ChaosErrors.InvalidRule.With("Chaos rule requires an initialized Id.");
        }

        return rule.Action switch
        {
            ChaosAction.Delay when rule.DelayMs < 0 => ChaosErrors.InvalidRule.With("DelayMs must be zero or positive."),
            ChaosAction.HoldUntil when rule.BarrierId is not { } barrier || !barrier.IsInitialized() =>
                ChaosErrors.InvalidRule.With("HoldUntil rules require an initialized BarrierId."),
            ChaosAction.Duplicate when rule.DuplicateCount is < 2 or > MaxDuplicateCount =>
                ChaosErrors.InvalidRule.With(
                    string.Create(CultureInfo.InvariantCulture, $"Duplicate rules require DuplicateCount between 2 and {MaxDuplicateCount}.")),
            ChaosAction.HoldUntil
            or ChaosAction.Delay
            or ChaosAction.Drop
            or ChaosAction.Duplicate
            or _ => null,
        };
    }
}
