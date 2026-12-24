using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Asks for the one merge step of Sindri (seam B). Exactly one of <paramref name="Card"/> and <paramref name="Pull"/>.</summary>
/// <param name="Head">The head sha the caller saw; a moved head is refused.</param>
/// <param name="RequestId">A lower-case UUID; the same request again gives the first answer.</param>
/// <param name="Card">The card, or null.</param>
/// <param name="Pull">The pull request ('owner/name#42'), or null. One without a card always counts as 'ask'.</param>
public sealed record MergeCardRequest(string Head, MergeRequestId RequestId, string? Card = null, string? Pull = null) : ICommand<MergeCardResponse>;
