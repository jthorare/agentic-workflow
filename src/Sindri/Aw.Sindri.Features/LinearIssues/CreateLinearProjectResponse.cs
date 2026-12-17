namespace Aw.Sindri.Features.LinearIssues;

/// <summary>A project that is in Linear. The Projects page shows it after the projects feed's next tick.</summary>
/// <param name="Outcome">Always 'applied': an unknown outcome is the error SND-LINEAR-011.</param>
/// <param name="ClientId">The id the caller sent.</param>
/// <param name="Project">The project as Linear answered.</param>
/// <param name="Slow">True when the project was found only on the one re-read after Linear gave no answer.</param>
internal sealed record CreateLinearProjectResponse(string Outcome, string ClientId, LinearProjectWriteView Project, bool Slow);
