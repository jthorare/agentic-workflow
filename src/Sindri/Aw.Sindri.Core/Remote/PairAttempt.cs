namespace Aw.Sindri.Core.Remote;

/// <summary>How one pairing attempt ended.</summary>
/// <param name="Device">The device the code paired, or null when the code was wrong, expired, used or replaced by a newer one.</param>
public sealed record PairAttempt(PairedDevice? Device);
