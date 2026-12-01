namespace Aw.Meta.Core.Merge;

/// <summary>A lane whose messages the review facts replay.</summary>
/// <param name="Name">The lane's session name ("team-lane").</param>
/// <param name="Address">The sender address of that lane's running session; null when none was found.</param>
public sealed record LaneRef(string Name, string? Address);
