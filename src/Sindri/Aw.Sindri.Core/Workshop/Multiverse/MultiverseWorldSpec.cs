namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Input specification for adding one branch world to a Multiverse session.</summary>
/// <param name="Id">Unique world identifier.</param>
/// <param name="Branch">Git branch name (for example main or fix/idempotent-checkout).</param>
/// <param name="Label">Human-readable pane label.</param>
/// <param name="Url">Local loopback origin URL serving this branch world.</param>
public sealed record MultiverseWorldSpec(
    MultiverseWorldId Id,
    string Branch,
    string Label,
    Uri Url);
