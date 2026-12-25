using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>'launch.returned' (issue 6385): the agent of a launch that ended as lost sends heartbeats again, or has gone silent once more.</summary>
/// <param name="Launch">The launch.</param>
/// <param name="Item">Its item.</param>
/// <param name="Running">True while it beats again; false once it is silent.</param>
/// <param name="Agent">The agent it was launched with; null on an event recorded before the field.</param>
/// <param name="Until">The last moment it can be brought back, in the time zone of the computer that recorded it; null on an older event.</param>
public sealed record LaunchReturned([property: JsonPropertyName("launchId")] LaunchId Launch, ItemId Item, bool Running,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AgentId? Agent = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? Until = null);
