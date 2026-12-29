using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.Boards;

/// <summary>Creates or updates a column-to-workflow binding on a board (issue 5248).</summary>
internal sealed record SaveBoardBindingRequest(
    string Board,
    string Column,
    string Event,
    string? Workflow,
    string? ActionName = null,
    BoardBindingFilter? Filter = null,
    IReadOnlyDictionary<string, string>? InputMap = null,
    string? OutcomeDestination = null,
    string? Id = null,
    IReadOnlyList<BoardColumnSkill>? Skills = null,
    IReadOnlyDictionary<string, string>? OutcomeRoutes = null) : ICommand<BoardBindingResponse>;
