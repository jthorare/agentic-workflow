namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/boards/{board}/bindings body.</summary>
public sealed record SaveBoardBindingBody(
    string Column,
    string Event,
    string? Workflow,
    string? ActionName = null,
    BoardBindingFilterView? Filter = null,
    IReadOnlyDictionary<string, string>? InputMap = null,
    string? OutcomeDestination = null,
    string? Id = null,
    IReadOnlyList<ColumnSkillView>? Skills = null);
