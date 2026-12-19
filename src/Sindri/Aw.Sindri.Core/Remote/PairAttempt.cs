namespace Aw.Sindri.Core.Remote;

/// <summary>How one pairing attempt ended.</summary>
/// <param name="Device">The device the code paired, or null when the code was wrong, expired, used or burned.</param>
/// <param name="Burned">True when this wrong attempt was the one that burned the active code.</param>
public sealed record PairAttempt(PairedDevice? Device, bool Burned);
