using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>The agents a new card of a board can start with (issue 7014).</summary>
/// <param name="Agents">The same lines an opened card without an agent offers; the marked one is what a plain Start takes.</param>
internal sealed record ListBoardAgentsResponse(IReadOnlyList<CardSeatChoice> Agents);
