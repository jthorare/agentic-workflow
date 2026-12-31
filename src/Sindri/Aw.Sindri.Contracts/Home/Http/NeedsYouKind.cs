using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Connections.Http;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The kind of a needs-you row (API spec §3.6).</summary>
[JsonConverter(typeof(StrictEnumConverter<NeedsYouKind>))]
public enum NeedsYouKind
{
    /// <summary>A pending decision.</summary>
    [JsonStringEnumMemberName("decision")]
    Decision,

    /// <summary>A parked or escalated instance.</summary>
    [JsonStringEnumMemberName("park")]
    Park,

    /// <summary>A background service whose last run failed.</summary>
    [JsonStringEnumMemberName("failure")]
    Failure,

    /// <summary>The live profile changed since approval.</summary>
    [JsonStringEnumMemberName("profile")]
    Profile,

    /// <summary>A setup step that waits for the owner or failed (setup-once spec §7.3).</summary>
    [JsonStringEnumMemberName("setup")]
    Setup,

    /// <summary>A changed workflow that waits for its own approval (setup-once spec §5.3, §7.3).</summary>
    [JsonStringEnumMemberName("recipe")]
    Recipe,

    /// <summary>A connection whose token could not be refreshed and has to be signed in again (connections PR 10b).</summary>
    [JsonStringEnumMemberName("connection")]
    Connection,

    /// <summary>A note a graph 'notify' node posted; it clears when the owner opens its run or dismisses it, or when the run is cancelled.</summary>
    [JsonStringEnumMemberName("workflow-notify")]
    WorkflowNotify,

    /// <summary>A question a graph 'ask_owner' node asked; it clears when it is answered or its run ends.</summary>
    [JsonStringEnumMemberName("question")]
    Question,

    /// <summary>A live workflow run that ended failed and the owner has not opened yet; it clears when the run is seen.</summary>
    [JsonStringEnumMemberName("run-failed")]
    RunFailed,

    /// <summary>A lost agent that reports again and waits for a person to bring it back (issue 6385).</summary>
    [JsonStringEnumMemberName("agent-back")]
    AgentBack,

    /// <summary>A card's agent that waits for an answer now (issue 6878). Read at request time; it goes when the agent is answered or ended.</summary>
    [JsonStringEnumMemberName("agent-asks")]
    AgentAsks,

    /// <summary>A card that Auto-move stopped because it went round as often as it may; it goes when the card moves.</summary>
    [JsonStringEnumMemberName("card-stopped")]
    CardStopped,
}
