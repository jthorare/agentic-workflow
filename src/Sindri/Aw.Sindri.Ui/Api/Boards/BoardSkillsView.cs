namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>GET /sindri/boards/{board}/skills response.</summary>
internal sealed record BoardSkillsView(string Board, string? Repo, bool CheckedOut, IReadOnlyList<BoardSkillView>? Skills);
