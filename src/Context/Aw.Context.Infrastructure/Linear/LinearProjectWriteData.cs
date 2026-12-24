namespace Aw.Context.Infrastructure.Linear;

/// <summary>The data of the ProjectCreate and ProjectUpdate operations: the one that ran has its payload, the other is absent.</summary>
/// <param name="ProjectCreate">The ProjectCreate Linear serves.</param>
/// <param name="ProjectUpdate">The ProjectUpdate Linear serves.</param>
internal sealed record LinearProjectWriteData(LinearProjectWritePayload? ProjectCreate = null, LinearProjectWritePayload? ProjectUpdate = null);
