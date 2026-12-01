using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>'messages.notify' (messages spec §9.9, Release 2).</summary>
/// <param name="Rules">The notification rules; their shape arrives with Release 2, so the value is kept as written and not checked yet.</param>
/// <param name="Preview">'on' shows message text in a notification; default 'off'.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessagesNotifySettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Rules = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Preview = null);
