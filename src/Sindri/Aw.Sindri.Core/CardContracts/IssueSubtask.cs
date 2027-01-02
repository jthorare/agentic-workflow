namespace Aw.Sindri.Core.CardContracts;

/// <summary>A stored issue that has a parent.</summary>
/// <param name="Parent">The parent's key, 'ENG-3'.</param>
/// <param name="IssueKey">The issue's own key.</param>
/// <param name="Title">Its title.</param>
/// <param name="StateType">The state's type; null when unknown.</param>
/// <param name="State">Linear's word for the state.</param>
public sealed record IssueSubtask(string Parent, string IssueKey, string Title, string? StateType, string? State);
