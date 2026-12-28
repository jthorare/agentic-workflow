namespace Aw.Sindri.Features.GetWorkshop;

/// <summary>A settings file as a person sees it before the approval: what it sets, never the values.</summary>
/// <param name="Path">Its path in the worktree.</param>
/// <param name="Found">Whether it is there.</param>
/// <param name="Names">The variables it sets.</param>
internal sealed record WorkshopSettingsView(string Path, bool Found, IReadOnlyList<string> Names);
