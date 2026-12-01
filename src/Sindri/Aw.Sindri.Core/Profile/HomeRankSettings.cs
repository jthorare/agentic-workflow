using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'home.rank' section: the second sort key of the Home list.</summary>
/// <param name="Weights">A weight from 0 to 9 per row reason, keyed by the reason's name (such as 'dm' or 'review-requested'). A reason left out keeps the spec's default.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HomeRankSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, int>? Weights = null);
