namespace Aw.Sindri.Core.Events;

/// <summary>The audit row of one gateway token request: who asked is the envelope's actor, the rest is here. Never holds the token. Not public.</summary>
/// <param name="Target">The repo the token was for, or the directory asked about when no repo matched.</param>
/// <param name="Code">'ok', or the error code the request ended with.</param>
public sealed record GatewayTokenMinted(string Target, string Code);
