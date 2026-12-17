using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>A fenced append that passed the fence: the decision as recorded (with the fence's holds merged in) and the fence step.</summary>
/// <param name="Decision">The decision with the step's holds merged in.</param>
/// <param name="Recorded">Whether the record took it.</param>
/// <param name="Step">The accepted fence step.</param>
public sealed record RecheckAppend(ReadinessDecision Decision, bool Recorded, RecheckStep Step);
