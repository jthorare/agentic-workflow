namespace Aw.Sindri.Contracts.Linear;

/// <summary>The write key's state after a save.</summary>
/// <param name="State">resolves or scopeUnknown ("Linear doesn't say if this key can write").</param>
public sealed record LinearWriteState(string State);
