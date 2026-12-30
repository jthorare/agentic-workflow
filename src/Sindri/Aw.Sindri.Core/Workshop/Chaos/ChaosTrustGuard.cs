using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>
/// Enforces the D5 URL trust boundary: refuses write/mutation chaos rules on <see cref="UrlTrustTier.Foreign"/> and
/// <see cref="UrlTrustTier.Preview"/> origins, and tags resources outside local proxy coverage as <see cref="ResourceCoverage.Uncovered"/>.
/// </summary>
public static class ChaosTrustGuard
{
    private static readonly string[] _writeMethods = ["POST", "PUT", "PATCH", "DELETE", "WS"];

    /// <summary>Returns true when <paramref name="method"/> is a write/mutation method or a wildcard that can match writes.</summary>
    /// <param name="method">HTTP or transport method name.</param>
    /// <returns>True when the method can mutate upstream state.</returns>
    public static bool IsWriteOrWildcardMethod(string? method)
    {
        var trimmed = method?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || string.Equals(trimmed, "*", StringComparison.Ordinal))
        {
            return true;
        }

        return _writeMethods.Contains(trimmed, StringComparer.OrdinalIgnoreCase);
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
        if (rule.Action == ChaosAction.Delay && rule.DelayMs < 0)
        {
            return ChaosErrors.InvalidRule.With("DelayMs must be zero or positive.");
        }

        if (rule.Action == ChaosAction.HoldUntil && rule.BarrierId is null)
        {
            return ChaosErrors.InvalidRule.With("HoldUntil rules require a non-null BarrierId.");
        }

        if (rule.Action == ChaosAction.Duplicate && rule.DuplicateCount < 2)
        {
            return ChaosErrors.InvalidRule.With("Duplicate rules require DuplicateCount >= 2.");
        }

        return null;
    }
}
