namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>An explicit deferral of a requirement. Only a person can approve one ('human:&lt;login&gt;'); an agent session can't.</summary>
/// <param name="ApprovedBy">The approving actor.</param>
/// <param name="Reason">Why the requirement waits.</param>
public sealed record Deferral(string ApprovedBy, string Reason);
