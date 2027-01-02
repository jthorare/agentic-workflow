namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>SaveBoardBindingBody on the HTTP API.</summary>
public sealed record SaveBoardBindingBody(
    string Column,
    string Event,
    string? Workflow = null,
    string? ActionName = null,
    BoardBindingFilter? Filter = null,
    IReadOnlyDictionary<string, string>? InputMap = null,
    string? OutcomeDestination = null,
    string? Id = null,
    IReadOnlyList<BoardColumnSkill>? Skills = null,
    int? MaxAutoEntries = null,
    IReadOnlyDictionary<string, string>? OutcomeRoutes = null,
    string? Guidance = null,
    IReadOnlyList<string>? Workflows = null,
    IReadOnlyList<string>? MemoryNames = null,
    int? MemoryLimit = null,
    bool ClearMemoryNames = false,
    EnterWorkflowOrder? WorkflowOrder = null);
