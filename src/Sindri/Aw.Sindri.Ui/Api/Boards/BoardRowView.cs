namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>One board.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Columns">The column names, left to right.</param>
/// <param name="Repo">The repo (owner/name) its open-PR radar reads; null for every synced repo.</param>
/// <param name="AutoMove">True when bound workflows may automatically move cards on success.</param>
internal sealed record BoardRowView(string Id, string Name, IReadOnlyList<string>? Columns, string? Repo = null, bool AutoMove = false);
