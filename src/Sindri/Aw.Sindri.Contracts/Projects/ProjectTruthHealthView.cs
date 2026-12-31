namespace Aw.Sindri.Contracts.Projects;

/// <summary>The health Sindri derives from a project's open PRs, beside Linear's.</summary>
/// <param name="Level">"onTrack", "atRisk", "offTrack" or "unknown"; a level this build doesn't know is kept as served.</param>
/// <param name="Reason">The counts in words ("At risk: 3 of 9 PRs red").</param>
/// <param name="Blocked">Distinct blocked PRs, excluding drafts. Older servers omit this count.</param>
public sealed record ProjectTruthHealthView(string Level, string Reason, int? Blocked = null);
