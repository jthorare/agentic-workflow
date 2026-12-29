namespace Aw.Sindri.Features.Search;

/// <summary>A tracker issue a search found.</summary>
/// <param name="Key">Its key, 'ENG-12'.</param>
/// <param name="Title">Its title.</param>
/// <param name="State">The name of its state.</param>
/// <param name="Url">Its page, or null.</param>
internal sealed record SearchIssueView(string Key, string Title, string State, string? Url);
