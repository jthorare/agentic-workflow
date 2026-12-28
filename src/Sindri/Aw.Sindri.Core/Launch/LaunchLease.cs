namespace Aw.Sindri.Core.Launch;

/// <summary>How long a launch lives without contact, and so how long a lost agent can be brought back.</summary>
internal static class LaunchLease
{
    // why: here and not in LaunchRules, or the Needs you rows and the launches would depend on each other (ARCH-CYCLE-001)
    /// <summary>30 minutes.</summary>
    internal static TimeSpan Length { get; } = TimeSpan.FromMinutes(30);
}
