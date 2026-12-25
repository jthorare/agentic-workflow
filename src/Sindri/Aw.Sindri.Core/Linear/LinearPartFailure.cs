namespace Aw.Sindri.Core.Linear;

/// <summary>A part of the workspace's lookups whose last read from Linear failed. The rows served for it are the last stored ones.</summary>
/// <param name="Part">teams, projects or initiatives.</param>
/// <param name="Code">The failure's code, 'SND-CONTEXT-010'.</param>
public sealed record LinearPartFailure(string Part, string Code);
