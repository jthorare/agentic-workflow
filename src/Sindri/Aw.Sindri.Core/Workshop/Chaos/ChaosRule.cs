namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>One deterministic event-order or fault-injection rule in a Time Strip schedule.</summary>
/// <param name="Id">Unique rule identifier.</param>
/// <param name="PathPattern">Substring or prefix matched against the request path (empty or '*' matches all paths).</param>
/// <param name="Method">HTTP/transport method to match (empty or '*' matches all methods).</param>
/// <param name="Action">Chaos action to perform on match.</param>
/// <param name="DelayMs">Delay duration in milliseconds when <see cref="Action"/> is <see cref="ChaosAction.Delay"/>.</param>
/// <param name="BarrierId">Barrier identifier when <see cref="Action"/> is <see cref="ChaosAction.HoldUntil"/>.</param>
/// <param name="DuplicateCount">Number of deliveries when <see cref="Action"/> is <see cref="ChaosAction.Duplicate"/> (defaults to 2).</param>
public sealed record ChaosRule(
    ChaosRuleId Id,
    string PathPattern,
    string Method,
    ChaosAction Action,
    int DelayMs = 0,
    ChaosBarrierId? BarrierId = null,
    int DuplicateCount = 2)
{
    /// <summary>Returns true when this rule matches the supplied request method and path.</summary>
    /// <param name="method">Incoming request method.</param>
    /// <param name="path">Incoming request path.</param>
    /// <returns>True on match.</returns>
    public bool Matches(string method, string path)
    {
        var methodTrimmed = (Method ?? string.Empty).Trim();
        var incomingMethod = (method ?? string.Empty).Trim();
        if (methodTrimmed.Length > 0 && !string.Equals(methodTrimmed, "*", StringComparison.Ordinal)
            && !string.Equals(methodTrimmed, incomingMethod, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var patternTrimmed = (PathPattern ?? string.Empty).Trim();
        if (patternTrimmed.Length == 0 || string.Equals(patternTrimmed, "*", StringComparison.Ordinal))
        {
            return true;
        }

        return (path ?? string.Empty).Contains(patternTrimmed, StringComparison.Ordinal);
    }
}
