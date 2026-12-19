namespace Aw.Sindri.Core.Remote;

/// <summary>A freshly minted pair code's row. The code itself is not here: the ledger keeps only its SHA-256.</summary>
/// <param name="ExpiresAt">When the code stops pairing.</param>
public sealed record PairCodeMinted(DateTimeOffset ExpiresAt);
