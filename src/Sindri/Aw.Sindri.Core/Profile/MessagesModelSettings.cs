using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>'messages.model' (messages spec §9.1, §11): the starred channels a model may read; never a DM, a group DM or a Slack Connect conversation.</summary>
/// <param name="Allow">Slack channel ids ('C…' or 'G…'); default empty.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessagesModelSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Allow = null);
