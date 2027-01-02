using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The boards, or one board composed with the open PRs.</summary>
/// <param name="AsOf">How fresh the views are.</param>
/// <param name="Boards">Every board, oldest first (also when one board is asked for).</param>
/// <param name="Sessions">Every session link (a session tied to a card, an issue or a PR), newest first.</param>
/// <param name="Board">The board asked for, composed with its PR-only cards and the 'PRs left behind' count; null for the list.</param>
public sealed record GetBoardsResponse(AsOf AsOf, IReadOnlyList<BoardRow> Boards, ComposedBoard? Board, IReadOnlyList<SessionLinkRow> Sessions);
