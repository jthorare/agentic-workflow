namespace Aw.Sindri.Ui.Api.Search;

/// <summary>A pull request a search found.</summary>
/// <param name="Repo">owner/name.</param>
/// <param name="Number">Its number.</param>
/// <param name="Title">Its title.</param>
/// <param name="Url">Its page, or null.</param>
internal sealed record SearchPull(string Repo, int Number, string Title, string? Url);
