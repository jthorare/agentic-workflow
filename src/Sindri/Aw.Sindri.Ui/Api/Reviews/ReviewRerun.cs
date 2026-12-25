namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>The answer of <see cref="ReviewRerunSend"/>.</summary>
/// <param name="Outcome">rerun, moved or nothing.</param>
internal sealed record ReviewRerun(string Outcome);
