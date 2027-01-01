namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>GET /sindri/boards/{board}/bindings response.</summary>
internal sealed record BoardBindingsListView(string Board, bool AutoMove, IReadOnlyList<BoardBindingRowView>? Bindings, IReadOnlyList<string>? Circles = null, IReadOnlyList<BoardBindingRowView>? SkillRules = null);
