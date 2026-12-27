using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Asks for the one merge step of Sindri (seam B). Exactly one of <paramref name="Card"/> and <paramref name="Pull"/>.</summary>
/// <param name="Head">The head sha the caller saw; a moved head is refused.</param>
/// <param name="RequestId">A lower-case UUID. Only a merge that happened is replayed for it; a refusal is checked again.</param>
/// <param name="Card">The card, or null.</param>
/// <param name="Pull">The pull request ('owner/name#42'), or null. One without a card always counts as 'ask'.</param>
/// <param name="How">'press' (the default) or 'drag'. It counts only on the owner's own call; on any other call it is ignored.</param>
public sealed record MergeCardRequest(string Head, MergeRequestId RequestId, string? Card = null, string? Pull = null, MergeGesture How = MergeGesture.Press) : ICommand<MergeCardResponse>
{
    /// <summary>The base branch of <see cref="Pull"/> as the caller saw it; a moved one is refused.</summary>
    public string? Base { get; init; }
}
