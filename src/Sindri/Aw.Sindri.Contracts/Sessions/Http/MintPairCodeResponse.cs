namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>A new pair code. This answer is the only place the code exists outside the owner's screen: the ledger keeps its SHA-256.</summary>
/// <param name="Code">The code, in groups of five.</param>
/// <param name="ExpiresAt">When it stops pairing.</param>
/// <param name="Tunnel">The ssh command to run on the other machine.</param>
/// <param name="Url">The address to open there.</param>
public sealed record MintPairCodeResponse(string Code, DateTimeOffset ExpiresAt, string Tunnel, string Url)
{
    /// <inheritdoc />
    public override string ToString() => "MintPairCodeResponse(hidden)";
}
