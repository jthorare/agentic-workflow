namespace Aw.Sindri.Core.Home;

/// <summary>The revive rule's answer for one done row (home spec §5.4).</summary>
/// <param name="Revive">True when the row goes back to open.</param>
/// <param name="Reason">Why, in a few words.</param>
public sealed record HomeReviveDecision(bool Revive, string Reason);
