using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>'messages.connect' (messages spec §8.1): Slack Connect conversations.</summary>
/// <param name="Store">'on' stores Slack Connect text; default 'off' (metadata only).</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessagesConnectSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Store = null);
