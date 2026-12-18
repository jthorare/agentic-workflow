namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>The base branch's required checks. Not known is never the same as nothing required.</summary>
/// <param name="Known">Whether every policy source was read.</param>
/// <param name="Contexts">Each required context and the App it must come from (null for any).</param>
public sealed record ObservedPullPolicy(bool Known, IReadOnlyList<ObservedPullRequirement> Contexts);
