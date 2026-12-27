using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>The shared boards.</summary>
/// <param name="Definitions">One per board.</param>
public sealed record ListBoardDefinitionsResponse(IReadOnlyList<BoardDefinitionEntry> Definitions);
