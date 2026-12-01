namespace Aw.Sindri.Core.Home;

/// <summary>One collector observation of a source, as the revive rule reads it (home spec §5.4).</summary>
/// <param name="Kind">What happened.</param>
/// <param name="At">When it happened.</param>
/// <param name="AddressedToOwner">True when it is aimed at the owner: their session, their PR, a request to them.</param>
/// <param name="HeadSha">The PR's head commit now, or null when the source is not a PR.</param>
public sealed record HomeActivity(HomeActivityKind Kind, DateTimeOffset At, bool AddressedToOwner, string? HeadSha);
