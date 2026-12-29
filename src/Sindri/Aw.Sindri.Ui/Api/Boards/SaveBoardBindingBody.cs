namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>POST /sindri/boards/{board}/bindings body.</summary>
internal sealed record SaveBoardBindingBody(
    string Column,
    string Event,
    string? Workflow,
    string? ActionName = null,
    BoardBindingFilterView? Filter = null,
    IReadOnlyDictionary<string, string>? InputMap = null,
    string? OutcomeDestination = null,
    string? Id = null,
    IReadOnlyList<ColumnSkillView>? Skills = null);
