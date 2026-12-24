namespace Aw.Context.Infrastructure.Linear;

/// <summary>What projectCreate and projectUpdate answer.</summary>
/// <param name="Success">The Success Linear serves; false is a refusal even in a 200.</param>
/// <param name="Project">The Project Linear serves.</param>
internal sealed record LinearProjectWritePayload(bool Success = false, LinearLiveProject? Project = null);
