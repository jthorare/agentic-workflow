namespace Aw.Sindri.Core.Home;

/// <summary>A page of Home rows to read (home spec §8).</summary>
/// <param name="Group">One group, or null for both.</param>
/// <param name="States">The states to include.</param>
/// <param name="After">The id of the last row of the previous page, or null.</param>
/// <param name="Limit">The most rows to return.</param>
/// <param name="Scope">What an agent session may see, or null for the owner, who sees every row.</param>
/// <param name="Filter">The project, repo and urgency to narrow the page to (issue 5250), or null for every row.</param>
/// <param name="Channel">One queue (owner or minion), or null for both. The counts cover both.</param>
public sealed record HomeQuery(HomeGroup? Group, IReadOnlyList<HomeState> States, string? After, int Limit, HomeScope? Scope = null, HomeFilter? Filter = null, HomeChannel? Channel = null);
