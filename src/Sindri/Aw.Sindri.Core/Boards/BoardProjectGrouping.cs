using System.Text.Json.Serialization;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Core.Boards;

/// <summary>Cards already on a board grouped under their stable Linear project key (issue 5253).</summary>
public sealed record BoardProjectGrouping(IReadOnlyList<BoardProjectGroup> Groups, bool Stale, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProjectSourceFreshness? Linear = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StaleReason = null);
