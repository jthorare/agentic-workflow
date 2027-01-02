namespace Aw.Sindri.Core.CardContracts;

/// <summary>The Linear issue fields needed to place a triage card onto the dedicated Triage board.</summary>
/// <param name="Key">The Linear issue key (for example 'FRN-8991').</param>
/// <param name="Record">The Context record key ('linear:issue/&lt;uuid&gt;').</param>
/// <param name="Title">The issue title.</param>
/// <param name="Url">The Linear issue URL, or null when not stored.</param>
/// <param name="Repo">Optional destination repository name when unambiguous; null lets the board read every synced repo.</param>
public sealed record TriageBoardIssue(string Key, string Record, string Title, string? Url, string? Repo);
