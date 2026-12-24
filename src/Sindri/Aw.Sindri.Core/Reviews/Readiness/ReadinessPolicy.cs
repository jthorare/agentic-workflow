namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// The versioned review readiness policy (issue 5222, owner decision D1: reviewed locally plus an explicit clean Bugbot
/// verdict). A clean bot verdict counts only from an account id on <paramref name="BotAccountIds"/>, on a review submitted on the
/// head, whose whole body matches one of <paramref name="CleanFormats"/>. Empty lists mean nothing can count: the decision holds
/// with BOT-POLICY-UNCONFIGURED until the owner fills them in.
/// </summary>
/// <param name="Revision">The policy's revision; a new revision invalidates every decision made under the old one.</param>
/// <param name="BotAccountIds">The bot accounts' immutable ids whose reviews may carry a clean verdict.</param>
/// <param name="CleanFormats">Anchored regular expressions a clean verdict's whole (trimmed) body must match.</param>
public sealed record ReadinessPolicy(int Revision, IReadOnlyList<long> BotAccountIds, IReadOnlyList<string> CleanFormats)
{
    /// <summary>The policy with nothing allowed: every decision holds until it is configured.</summary>
    public static ReadinessPolicy Unconfigured { get; } = new(0, [], []);
}
