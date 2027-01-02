using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A merge a workflow may make, for <see cref="MergeCardService"/>.</summary>
/// <param name="Card">The card.</param>
/// <param name="Head">The commit that was proven.</param>
/// <param name="AllowedBy">What allows it.</param>
/// <param name="Proven">Checks the card as it is under the card's lock.</param>
internal sealed record WorkflowMergeAsk(BoardCardId Card, string Head, MergeAllowedBy AllowedBy, Func<BoardCardRow, Result<Unit>> Proven);
