using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>One object that needs, or may soon need, the owner (home spec §3.1).</summary>
/// <param name="Id">'&lt;source&gt;:&lt;kind&gt;:&lt;source id&gt;'.</param>
/// <param name="Version">Starts at 1 and moves by 1 per change.</param>
/// <param name="Kind">The row's kind.</param>
/// <param name="Group">Needs you or moving.</param>
/// <param name="Title">The owner's words for it, scrubbed.</param>
/// <param name="Facts">Up to three facts, most important first.</param>
/// <param name="WaitsOn">Who has the next move.</param>
/// <param name="Since">When it started to need the owner.</param>
/// <param name="Rank">The rank record.</param>
/// <param name="BlocksList">The objects behind the blocks count, at most 20.</param>
/// <param name="Links">Cross-links to other objects.</param>
/// <param name="State">Open, snoozed, done or muted.</param>
/// <param name="SnoozeUntil">When a snoozed row wakes, or null.</param>
/// <param name="DoneAt">When a done row was marked done, or null.</param>
/// <param name="Actions">Action ids that apply, the first is the primary.</param>
/// <param name="Source">Where the facts came from.</param>
/// <param name="Repo">The profile repo the row is about, as its collector names it (home spec §9: a session reads only its repo's rows), or null for a row of no repo.</param>
/// <param name="Channel">The owner's queue or the minion queue (control-plane hardening PR 2); the owner's when not written, and then left out of the wire row.</param>
/// <param name="Decision">On a decision row (issue 5250): its identity, facts, surfaces, urgency, next action, project and card; null on every other row.</param>
public sealed record HomeRow(HomeRowId Id, long Version, HomeKind Kind, HomeGroup Group, string Title, IReadOnlyList<HomeFact> Facts, string WaitsOn, DateTimeOffset Since, HomeRank Rank, IReadOnlyList<HomeBlocked> BlocksList, IReadOnlyList<HomeLink> Links, HomeState State, DateTimeOffset? SnoozeUntil, DateTimeOffset? DoneAt, IReadOnlyList<string> Actions, HomeSource Source, RepoName? Repo = null, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] HomeDecision? Decision = null, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] HomeChannel Channel = HomeChannel.Owner);
