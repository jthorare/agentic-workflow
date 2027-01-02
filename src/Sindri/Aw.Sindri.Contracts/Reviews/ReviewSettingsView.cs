namespace Aw.Sindri.Contracts.Reviews;

/// <summary>Which review settings built the page: its name and where the repo matched ("review.projects[0]").</summary>
public sealed record ReviewSettingsView(string Name, string From);
