namespace Aw.Sindri.Contracts.Workshop;

/// <summary>A settings file: what it sets, never the values.</summary>
/// <param name="Path">Its path in the worktree.</param>
/// <param name="Found">Whether it is there.</param>
/// <param name="Names">The variables it sets.</param>
public sealed record WorkshopSettingsFileView(string Path, bool Found, IReadOnlyList<string> Names);
