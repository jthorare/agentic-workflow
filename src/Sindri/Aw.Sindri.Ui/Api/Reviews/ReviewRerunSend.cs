namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>POST /sindri/reviews/{owner}/{repo}/{number}/rerun (issue 3099).</summary>
/// <param name="Head">The head sha on the screen.</param>
internal sealed record ReviewRerunSend(string Head);
