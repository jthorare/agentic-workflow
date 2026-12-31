using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The question of a step Sindri was stopped in the middle of (teams seam 4).</summary>
/// <param name="What">The step's effect that may or may not have happened.</param>
/// <param name="Found">What Sindri saw when it looked.</param>
/// <param name="Question">What the owner has to answer.</param>
public sealed record StepRecoveryCheck(string What, string Found, string Question);
