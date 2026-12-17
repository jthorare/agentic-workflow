namespace Aw.Sindri.Core.Health;

/// <summary>Where a self-heal draft is.</summary>
/// <param name="Path">The draft's full path.</param>
/// <param name="Created">True when this call wrote it, false when the same failure already had a draft.</param>
public sealed record SelfHealDraftSaved(string Path, bool Created);
