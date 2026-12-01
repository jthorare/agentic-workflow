namespace Aw.Sindri.Core.Projects.Truth;

/// <summary>One fixed rule behind a project's derived health, in product words (issue 3168).</summary>
/// <param name="Level">The level the rule gives, or null for the line that defines a blocked PR.</param>
/// <param name="Text">The rule as the peek prints it.</param>
public sealed record ProjectHealthRule(ProjectTruthLevel? Level, string Text);
