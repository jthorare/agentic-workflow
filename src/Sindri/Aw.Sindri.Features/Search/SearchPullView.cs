namespace Aw.Sindri.Features.Search;

/// <summary>An open pull request a search found.</summary>
/// <param name="Repo">owner/name.</param>
/// <param name="Number">Its number.</param>
/// <param name="Title">Its title.</param>
/// <param name="Url">Its page, or null when the stored record has none.</param>
internal sealed record SearchPullView(string Repo, int Number, string Title, string? Url);
