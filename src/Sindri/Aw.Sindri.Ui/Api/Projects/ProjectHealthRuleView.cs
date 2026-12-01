namespace Aw.Sindri.Ui.Api.Projects;

/// <summary>One fixed rule behind a project's derived health (issue 3168), as the server words it.</summary>
/// <param name="Level">"offTrack", "atRisk", "unknown" or "onTrack"; null for the line that defines a blocked PR.</param>
/// <param name="Text">The rule in product words.</param>
internal sealed record ProjectHealthRuleView(string? Level, string Text);
