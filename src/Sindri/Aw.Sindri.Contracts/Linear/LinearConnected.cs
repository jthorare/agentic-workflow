namespace Aw.Sindri.Contracts.Linear;

/// <summary>200 of POST /sindri/linear/connection.</summary>
/// <param name="Saved">True.</param>
/// <param name="ProfileHash">The live profile's hash.</param>
/// <param name="Write">For a write key, its state; null for a read key.</param>
public sealed record LinearConnected(bool Saved, string ProfileHash, LinearWriteState? Write);
