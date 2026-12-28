namespace Aw.Sindri.Ui.Api.Search;

/// <summary>An issue a search found.</summary>
/// <param name="Key">Its key.</param>
/// <param name="Title">Its title.</param>
/// <param name="State">The name of its state.</param>
/// <param name="Url">Its page, or null.</param>
internal sealed record SearchIssue(string Key, string Title, string State, string? Url);
