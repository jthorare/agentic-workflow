namespace Aw.Sindri.Core.CardContracts;

/// <summary>Decision returned by <see cref="PrBabysitterGuard.Evaluate"/> (boards spec PR 6).</summary>
/// <param name="Allowed">True when automation may proceed; false when skipped.</param>
/// <param name="Code">Error/reason code when skipped, or null when allowed.</param>
/// <param name="Reason">Plain explanation when skipped, or null when allowed.</param>
public sealed record PrBabysitterDecision(bool Allowed, string? Code = null, string? Reason = null);
