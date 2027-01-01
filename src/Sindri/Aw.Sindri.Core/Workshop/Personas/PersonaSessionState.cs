namespace Aw.Sindri.Core.Workshop.Personas;

/// <summary>Immutable snapshot of one isolated persona's cookie jar and web storage.</summary>
/// <param name="Partition">Partition descriptor.</param>
/// <param name="Cookies">Isolated cookies stored in this partition.</param>
/// <param name="Storage">Isolated storage key/value entries stored in this partition.</param>
/// <param name="IsActive">True when this persona is the currently focused side-by-side pane.</param>
public sealed record PersonaSessionState(
    PersonaPartition Partition,
    IReadOnlyDictionary<string, string> Cookies,
    IReadOnlyDictionary<string, string> Storage,
    bool IsActive);
