using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>What applying did, or would do.</summary>
/// <param name="Board">The board.</param>
/// <param name="Setup">The setup as saved.</param>
/// <param name="Workflows">The workflows it saves.</param>
/// <param name="DryRun">True when nothing was written.</param>
public sealed record ApplyBoardDefinitionResponse(string Board, BoardSetup Setup, IReadOnlyList<AppliedWorkflow> Workflows, bool DryRun);
