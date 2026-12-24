namespace Aw.Sindri.Features.LinearIssues;

/// <summary>One Linear project write Sindri sent, as its event records it.</summary>
/// <param name="Type">'linear.project.created', 'linear.project.changed' or 'linear.project.update.posted'.</param>
/// <param name="Project">The project's key, 'linear:project/&lt;id&gt;'.</param>
/// <param name="ClientId">The client id of a create or a status update; null for a change.</param>
/// <param name="Fields">The field names a change set, comma-separated; null otherwise.</param>
internal sealed record LinearProjectWrite(string Type, string Project, string? ClientId, string? Fields);
