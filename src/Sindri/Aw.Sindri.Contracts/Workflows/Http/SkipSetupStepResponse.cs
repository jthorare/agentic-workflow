using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>What the skip did.</summary>
/// <param name="Step">The step.</param>
/// <param name="Skipped">Whether the step is skipped now.</param>
/// <param name="Changed">False when the profile already held that answer and was left alone.</param>
public sealed record SkipSetupStepResponse(SetupStepId Step, bool Skipped, bool Changed);
