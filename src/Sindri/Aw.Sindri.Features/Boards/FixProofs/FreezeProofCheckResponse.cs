namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>The check Sindri keeps.</summary>
/// <param name="Hash">Its SHA-256.</param>
/// <param name="Changed">False when the card had this very check already.</param>
public sealed record FreezeProofCheckResponse(string Hash, bool Changed);
