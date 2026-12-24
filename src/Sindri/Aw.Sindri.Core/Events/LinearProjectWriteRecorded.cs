namespace Aw.Sindri.Core.Events;

/// <summary>The payload of 'linear.project.created', 'linear.project.changed' and 'linear.project.update.posted': a project write Sindri sent to Linear for the owner (a create's or status update's client id is in the event key). No project text is in it.</summary>
/// <param name="Project">The project's key, 'linear:project/&lt;id&gt;'.</param>
/// <param name="Fields">The names of the fields a change set, comma-separated; null for a create or a status update.</param>
public sealed record LinearProjectWriteRecorded(string Project, string? Fields);
