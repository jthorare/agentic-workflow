namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>The answer of <see cref="ReviewRerunSend"/>.</summary>
/// <param name="Outcome">rerun, partial, partial-running, moved, nothing or refused.</param>
/// <param name="Asked">The failed checks asked to run again.</param>
/// <param name="Accepted">Of those, the ones GitHub took.</param>
/// <param name="Reason">GitHub's words for the first it refused.</param>
internal sealed record ReviewRerun(string Outcome, int Asked = 0, int Accepted = 0, string? Reason = null);
