namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>Run the failed checks of one commit again.</summary>
/// <param name="Head">The commit.</param>
internal sealed record ReviewRerunSend(string Head);
