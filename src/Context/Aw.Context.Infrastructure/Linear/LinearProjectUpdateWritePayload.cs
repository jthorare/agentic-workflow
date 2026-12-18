namespace Aw.Context.Infrastructure.Linear;

/// <summary>What projectUpdateCreate answers.</summary>
/// <param name="Success">The Success Linear serves; false is a refusal even in a 200.</param>
/// <param name="ProjectUpdate">The ProjectUpdate Linear serves.</param>
internal sealed record LinearProjectUpdateWritePayload(bool Success = false, LinearProjectUpdate? ProjectUpdate = null);
