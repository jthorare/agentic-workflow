using Aw.Sindri.Contracts.Boards.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Hand in the check of a card (POST /sindri/board-cards/proof-check, issue 7049). Sindri keeps a copy; another script starts over.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Script">A ui-evidence run script, as text.</param>
public sealed record FreezeProofCheckRequest(string Card, string Script);
