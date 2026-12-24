namespace Aw.Forge.Core.Pulls;

/// <summary>One required check context.</summary>
/// <param name="Context">The check's name.</param>
/// <param name="AppId">The App the check must come from, or null when any source may report it.</param>
/// <param name="Source">Where the requirement came from: protection or ruleset.</param>
public sealed record RequiredContext(string Context, long? AppId, string Source);
