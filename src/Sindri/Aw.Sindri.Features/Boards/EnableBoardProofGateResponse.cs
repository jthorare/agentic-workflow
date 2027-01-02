using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the proof gate put on a board.</summary>
/// <param name="Board">The board with its settings and columns.</param>
/// <param name="Workflows">The board's proof workflows.</param>
/// <param name="Rules">The column rules it saved or left alone.</param>
/// <param name="Notes">What the owner still has to do.</param>
internal sealed record EnableBoardProofGateResponse(BoardRow Board, IReadOnlyList<BoardProofWorkflow> Workflows,
    IReadOnlyList<BoardProofRule> Rules, IReadOnlyList<string> Notes);
