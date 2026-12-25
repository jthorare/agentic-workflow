using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Missions;

/// <summary>The Linear milestone a mission shows as (issue 6110).</summary>
public sealed record MissionMilestone(string Key, string Name, string Project, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Url = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TargetDate = null);
