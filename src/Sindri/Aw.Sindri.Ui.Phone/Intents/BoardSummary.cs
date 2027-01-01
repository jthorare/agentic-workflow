namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Cached board metadata used to resolve spoken board names without an extra round-trip.</summary>
/// <param name="Id">The board's id.</param>
/// <param name="Name">The board's display name.</param>
/// <param name="AutoMove">Whether bound workflows may automatically move cards on success.</param>
/// <param name="DefaultColumn">The board's first column name, or null when unknown.</param>
internal sealed record BoardSummary(string Id, string Name, bool AutoMove = false, string? DefaultColumn = null);
