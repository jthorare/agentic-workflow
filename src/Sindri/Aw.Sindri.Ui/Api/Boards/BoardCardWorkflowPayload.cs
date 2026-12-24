namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>JSON payload handed to POST /sindri/workflows/{slug}/runs when triggered from a board card's Quick Action.</summary>
/// <param name="CardId">The stored board card id.</param>
/// <param name="Title">The card's cleaned title.</param>
/// <param name="IssueKey">The card's linked issue key, or null.</param>
/// <param name="PrimaryPr">The card's primary PR ('owner/name#42'), or null.</param>
internal sealed record BoardCardWorkflowPayload(string CardId, string Title, string? IssueKey = null, string? PrimaryPr = null);
