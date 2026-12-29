namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What a stored card stands for.</summary>
/// <param name="Kind">'linear' for a Linear issue, whose title a sync writes; else 'local'.</param>
internal sealed record CardSourceRefView(string Kind);
