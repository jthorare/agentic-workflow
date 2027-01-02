using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>The screens whose new picture is the one to compare with now.</summary>
/// <param name="Card">The card.</param>
/// <param name="Head">The commit.</param>
/// <param name="Accepted">The screens' names.</param>
public sealed record AcceptProofBaselineResponse(BoardCardId Card, string Head, IReadOnlyList<string> Accepted);
