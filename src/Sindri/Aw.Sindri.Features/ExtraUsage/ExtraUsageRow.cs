using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>One launch at the daily cap.</summary>
/// <param name="LaunchId">The launch.</param>
/// <param name="Session">Its session's ref, or null when no live session is known for it.</param>
/// <param name="Name">What a person calls it: the session's title, its card or workflow, else its ref.</param>
/// <param name="State">Where the owner's answer stands.</param>
/// <param name="NeededMicroUsd">The most the refused request can cost.</param>
/// <param name="MaxMicroUsd">What the owner approved for one request, or null.</param>
/// <param name="AskedAt">When the owner was asked.</param>
/// <param name="ExpiresAt">When the owner's time to answer is over.</param>
/// <param name="FallbackLockedBy">Why no other agent can take the work over, or null when one can.</param>
public sealed record ExtraUsageRow(
    LaunchId LaunchId, string? Session, string Name, ExtraUsageState State, long NeededMicroUsd, long? MaxMicroUsd,
    DateTimeOffset AskedAt, DateTimeOffset ExpiresAt, string? FallbackLockedBy);
