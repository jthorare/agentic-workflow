using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>'messages.away' (messages spec §9.6): when the owner counts as away, for the catch-up brief.</summary>
/// <param name="Hours">Hours without input; default 4.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessagesAwaySettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Hours = null);
