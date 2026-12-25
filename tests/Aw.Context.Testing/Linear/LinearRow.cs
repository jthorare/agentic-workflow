namespace Aw.Context.Testing.Linear;

/// <summary>A team, workflow state, member, label, cycle, project or initiative of the stateful fake Linear (only the columns that kind uses are set).</summary>
/// <param name="Id">The id.</param>
/// <param name="Name">The name.</param>
/// <param name="Key">A team's key ('ENG').</param>
/// <param name="Type">A workflow state's type (backlog, unstarted, started, completed, canceled); an initiative's status ('Active').</param>
/// <param name="TeamId">The team a workflow state, label or cycle belongs to (null for a workspace label or a cycle every team has).</param>
/// <param name="StartsAt">A cycle's start (ISO 8601).</param>
/// <param name="EndsAt">A cycle's end (ISO 8601).</param>
/// <param name="Color">A label's colour ('#eb5757').</param>
/// <param name="Active">False for a member who left.</param>
/// <param name="Lead">The name of a project's lead or an initiative's owner.</param>
/// <param name="Parent">The name of an initiative's parent.</param>
/// <param name="Links">The keys of a project's teams (null: every team) or the names of an initiative's own projects.</param>
internal sealed record LinearRow(string Id, string Name, string? Key = null, string? Type = null, string? TeamId = null, string? StartsAt = null, string? EndsAt = null, string? Color = null, bool Active = true, string? Lead = null, string? Parent = null, IReadOnlyList<string>? Links = null);
