using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Makes new pictures of a card's proof the ones to compare with (POST /sindri/board-cards/{card}/proof/accept-baseline). A person's only, at this computer or on a paired phone.</summary>
/// <param name="Card">The card.</param>
/// <param name="Head">The commit the person looked at.</param>
/// <param name="BaselineKey">The one screen to accept; null with <paramref name="AcceptAll"/>.</param>
/// <param name="AcceptAll">Accepts every screen that waits.</param>
public sealed record AcceptProofBaselineRequest(string Card, string Head, string? BaselineKey = null, bool AcceptAll = false)
    : ICommand<AcceptProofBaselineResponse>;
