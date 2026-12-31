namespace Aw.Sindri.Contracts.Boards;

/// <summary>GET /sindri/boards/{board}/bindings response.</summary>
public sealed record BoardBindingsListView(
    string Board,
    bool AutoMove,
    IReadOnlyList<BoardBindingRowView>? Bindings,
    IReadOnlyList<string>? Circles = null,
    IReadOnlyList<BoardBindingRowView>? SkillRules = null);
