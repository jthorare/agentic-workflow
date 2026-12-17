namespace Aw.Sindri.Features.LinearIssues;

/// <summary>200 of the project edit route: the edit is in Linear. The Projects page shows it after the projects feed's next tick.</summary>
/// <param name="Outcome">Always 'applied'.</param>
/// <param name="AlreadyApplied">True when every field was already at its new value, so nothing was sent.</param>
/// <param name="Project">The project as Linear has it now.</param>
/// <param name="Slow">True when the edit was found only on the one re-read after Linear gave no answer.</param>
internal sealed record LinearProjectChangeApplied(string Outcome, bool AlreadyApplied, LinearProjectWriteView Project, bool Slow);
