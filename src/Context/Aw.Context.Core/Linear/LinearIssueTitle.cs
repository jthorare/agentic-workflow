namespace Aw.Context.Core.Linear;

/// <summary>A stored issue as a search lists it: no description, comments or lookups.</summary>
/// <param name="Identifier">Its key, 'ENG-12'.</param>
/// <param name="Title">Its title.</param>
/// <param name="StateType">Linear's state type, or null.</param>
/// <param name="StateRaw">The name of its state, or null.</param>
/// <param name="Url">Its page, or null.</param>
public sealed record LinearIssueTitle(string Identifier, string Title, string? StateType, string? StateRaw, string? Url);
