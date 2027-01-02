using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The screens whose new picture is the one to compare with now.</summary>
/// <param name="Card">The card.</param>
/// <param name="Head">The commit.</param>
/// <param name="Accepted">The screens' names.</param>
public sealed record AcceptProofBaselineResponse(BoardCardId Card, string Head, IReadOnlyList<string> Accepted);
