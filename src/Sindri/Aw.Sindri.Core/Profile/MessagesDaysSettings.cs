using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>'messages.backfill' and 'messages.retain' (messages spec §5.3, §8.1): a number of days.</summary>
/// <param name="Days">The days; backfill defaults to 14, retain to 30.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessagesDaysSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Days = null);
