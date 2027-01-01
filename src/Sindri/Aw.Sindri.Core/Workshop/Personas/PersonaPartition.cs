namespace Aw.Sindri.Core.Workshop.Personas;

/// <summary>Isolated browser cookie and web-storage partition assigned to one split persona.</summary>
/// <param name="Id">Unique persona identifier.</param>
/// <param name="Label">Human-readable persona label shown on the side-by-side pane header.</param>
/// <param name="StorageKey">Unique partition key isolating cookies and local/session storage from sibling personas.</param>
/// <param name="Role">Optional application role tag (for example admin or viewer).</param>
public sealed record PersonaPartition(PersonaId Id, string Label, string StorageKey, string Role = "");
