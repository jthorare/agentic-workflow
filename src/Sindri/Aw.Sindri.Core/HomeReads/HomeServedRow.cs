using System.Text.Json.Serialization;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.HomeReads;

/// <summary>
/// A Home row as the reads serve it (issue 5250): the stored <see cref="HomeRow"/>, member for member, plus what is worked out when the answer is built. Nothing here is
/// stored or written to the ledger, so a served member never moves the view's schema.
/// </summary>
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
/// <param name="Decision">On a decision row (issue 5250): its identity, facts, surfaces, urgency, next action, project and card; null on every other row.</param>
/// <param name="Urgency">How much waits on the row, by the same rule the urgency filter uses (<see cref="HomeFilter.UrgencyOf"/>).</param>
/// <param name="Channel">The owner's queue or the minion queue; the owner's is left out of the wire row.</param>
public sealed record HomeServedRow(HomeRowId Id, long Version, HomeKind Kind, HomeGroup Group, string Title, IReadOnlyList<HomeFact> Facts, string WaitsOn, DateTimeOffset Since, HomeRank Rank, IReadOnlyList<HomeBlocked> BlocksList, IReadOnlyList<HomeLink> Links, HomeState State, DateTimeOffset? SnoozeUntil, DateTimeOffset? DoneAt, IReadOnlyList<string> Actions, HomeSource Source, RepoName? Repo, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomeDecision? Decision, HomeUrgency Urgency, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] HomeChannel Channel = HomeChannel.Owner)
{
    /// <summary>When the limit of an 'agent-limited' row resets, from the latest read of its source; null on every other row and when none is known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>The row to serve, its urgency worked out from what the caller may see of it (cut the row first, <see cref="HomeSessionCut.For"/>).</summary>
    /// <param name="row">The row.</param>
    /// <returns>The served row.</returns>
    public static HomeServedRow Of(HomeRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new HomeServedRow(row.Id, row.Version, row.Kind, row.Group, row.Title, row.Facts, row.WaitsOn, row.Since, row.Rank, row.BlocksList, row.Links, row.State, row.SnoozeUntil, row.DoneAt, row.Actions, row.Source, row.Repo, row.Decision, HomeFilter.UrgencyOf(row), row.Channel);
    }
}
