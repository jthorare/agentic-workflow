namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>One active requirement of the frozen brief.</summary>
/// <param name="Requirement">The stable requirement id, for example REQ-1.</param>
/// <param name="Owner">The code owner: the file or symbol that enforces it.</param>
/// <param name="Deferral">The explicit deferral, when the requirement is put off; null otherwise.</param>
public sealed record BriefRequirement(string Requirement, string Owner, Deferral? Deferral = null);
