namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The check Sindri keeps.</summary>
/// <param name="Hash">Its SHA-256.</param>
/// <param name="Changed">False when the card had this very check already.</param>
public sealed record FreezeProofCheckResponse(string Hash, bool Changed);
