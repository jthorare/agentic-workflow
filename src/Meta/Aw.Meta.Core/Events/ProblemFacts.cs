namespace Aw.Meta.Core.Events;

/// <summary>One open problem of a session as its events carry it, merged across the call hashes that share its key. Never error text.</summary>
/// <param name="Key">The problem key, "session|kind|resource|policy".</param>
/// <param name="Kind">The problem's kind (missing-exe, auth-expired, bad-args, missing-path, transient, unknown).</param>
/// <param name="Resource">What to fix: an executable, a host, a path or a call hash.</param>
/// <param name="Tool">The tool that failed.</param>
/// <param name="Failures">Failures recorded, added across the hashes.</param>
/// <param name="Denies">Calls the guard denied, added across the hashes.</param>
/// <param name="Advisories">Calls the guard allowed with advice, added across the hashes.</param>
/// <param name="DistinctErrors">The largest count of different error texts any of the hashes had; null when the guard did not say.</param>
public sealed record ProblemFacts(string Key, string Kind, string Resource, string Tool, int Failures, int Denies, int Advisories, int? DistinctErrors)
{
    /// <summary>The failure tier: 1, 2-3 or 4+.</summary>
    public string Tier => ProblemTier.Of(Failures);
}
