namespace Aw.Context.Core.Linear;

/// <summary>A new status update on a project.</summary>
/// <param name="Health">'onTrack', 'atRisk' or 'offTrack'.</param>
/// <param name="Body">The update as markdown, 1 to 65,536 characters.</param>
/// <param name="ClientId">The id the update is created with; a retry sends the same one.</param>
public sealed record LinearProjectUpdateDraft(string Health, string Body, LinearClientId ClientId);
