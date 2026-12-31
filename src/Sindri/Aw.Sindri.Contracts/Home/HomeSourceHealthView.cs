namespace Aw.Sindri.Contracts.Home;

/// <summary>One source of Home rows and whether Sindri could read it (issue 5250).</summary>
/// <param name="Name">The source's name ('workflow-questions'); the page prints its own words for it.</param>
/// <param name="State">'ok', 'stale', 'unavailable' or 'not-set-up' (this box has nothing to read).</param>
/// <param name="LastGoodRead">When it was last read whole, or null when it never was since Sindri started.</param>
/// <param name="Reason">Why it is not ok, or null.</param>
public sealed record HomeSourceHealthView(string Name, string State, DateTimeOffset? LastGoodRead, string? Reason = null);
