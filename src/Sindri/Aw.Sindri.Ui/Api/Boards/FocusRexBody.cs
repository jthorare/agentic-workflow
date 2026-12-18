namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The body of POST /sindri/rex/focus.</summary>
/// <param name="Block">The Rex block to focus.</param>
internal sealed record FocusRexBody(string Block);
