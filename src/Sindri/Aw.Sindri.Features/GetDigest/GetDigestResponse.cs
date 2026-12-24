namespace Aw.Sindri.Features.GetDigest;

/// <summary>The daily digest as it stands.</summary>
/// <param name="Enabled">Whether the profile turns it on.</param>
/// <param name="Timezone">The timezone its times are read in; null when it is off.</param>
/// <param name="NextDue">The next due time; null when it is off. Quiet hours can deliver it later.</param>
/// <param name="Latest">The newest digest, also when the digest is off now; null when none was delivered.</param>
internal sealed record GetDigestResponse(bool Enabled, string? Timezone, DateTimeOffset? NextDue, DigestView? Latest);
