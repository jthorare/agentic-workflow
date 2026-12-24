namespace Aw.Sindri.Core.Launch;

/// <summary>What <see cref="IPrHead"/> read.</summary>
/// <param name="Head">The PR head's sha on origin.</param>
/// <param name="Holds">True when the head is the commit looked for, descends from it or already has its change.</param>
public sealed record PrHeadState(string Head, bool Holds);
