using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Missions;

/// <summary>The Linear issue in a mission's milestone for one stage (issue 6110).</summary>
public sealed record MissionStageIssue(string Key, string Title, string State, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StateType = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Drifted = false);
