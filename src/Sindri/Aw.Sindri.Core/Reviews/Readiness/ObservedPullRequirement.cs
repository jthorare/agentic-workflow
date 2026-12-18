namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>One required check context.</summary>
/// <param name="Context">The check's name.</param>
/// <param name="AppId">The App it must come from, or null for any source.</param>
public sealed record ObservedPullRequirement(string Context, long? AppId);
