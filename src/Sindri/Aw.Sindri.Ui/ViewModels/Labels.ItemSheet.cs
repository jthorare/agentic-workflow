using System.Collections.Frozen;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the item sheet's empty states, row names and history headings (#3136).</summary>
internal static partial class Labels
{
    // An item timeline event type as product words; any other type shows as served.
    private static readonly FrozenDictionary<string, string> _timelineEvents = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["item.created"] = "Created",
        ["item.state-changed"] = "Status changed",
        ["item.linked"] = "Linked",
        ["item.noted"] = "Note",
        ["item.note"] = "Note",
        ["item.handoff"] = "Handed off",
        ["item.open-requested"] = "Opened",
        ["request.filed"] = "Request filed",
        ["decision.recorded"] = "Decision recorded",
        ["workflow.started"] = "Workflow started",
        ["workflow.transition"] = "Workflow updated",
        ["workflow.retired"] = "Workflow retired",
        ["workflow.node.taken-over"] = "Taken over",
        ["workflow.node.handed-back"] = "Handed back",
        ["launch.started"] = "Session started",
        ["launch.failed"] = "Session failed to start",
        ["session.ended"] = "Session ended",
        ["sandbox.denied"] = "Blocked in sandbox",
        ["sandbox.allowed"] = "Allowed in sandbox",
        ["launch.waiting"] = "Session waiting for a slot",
        ["launch.owner-waiting"] = "Session waiting on you",
        ["launch.returned"] = "Session returned",
        ["launch.revived"] = "Session brought back",
        ["launch.session-reported"] = "Session connected",
        ["launch.viewer-attached"] = "Viewer opened",
        ["launch.takeover-opened"] = "Takeover opened",
        ["session.usage"] = "Usage recorded",
        ["sandbox.limit-hit"] = "Sandbox limit reached",
        ["workflow.refused"] = "Workflow refused a trigger",
        ["workflow.shifted"] = "Workflow timers moved",
        ["workflow.notified"] = "Takeover notice sent",
        ["workflow.expired"] = "Workflow event expired",
        ["workflow.heavy"] = "Heavy job slot changed",
        ["workflow.injection"] = "Step inputs prepared",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The item sheet's Decisions section when the item has none.</summary>
    internal const string ItemNoDecisions = "No decisions yet.";

    /// <summary>The item sheet's Requests section when the item has none.</summary>
    internal const string ItemNoRequests = "No requests yet.";

    /// <summary>An item row's title button accessible name: "Open" and the item's title.</summary>
    /// <param name="title">The item's title (or id when blank).</param>
    /// <returns>"Open &lt;title&gt;".</returns>
    internal static string OpenItemName(string title) => "Open " + title;

    /// <summary>An item history row's heading in product words ("Created by you").</summary>
    /// <param name="type">The served event type ("item.created").</param>
    /// <param name="actor">The served actor ("human:prover").</param>
    /// <returns>The product-words heading.</returns>
    internal static string TimelineHeading(string type, string actor)
    {
        var what = _timelineEvents.TryGetValue(type, out var label) ? label : type;
        var who = actor.Length > 0 ? StartedByWords(actor) : string.Empty;
        return who.Length > 0 ? what + " by " + who : what;
    }
}
