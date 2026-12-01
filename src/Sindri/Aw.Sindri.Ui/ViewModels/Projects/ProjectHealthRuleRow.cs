namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One line of the peek's "How health is worked out" list (issue 3168).</summary>
/// <param name="Text">The rule, as the server words it.</param>
/// <param name="IsMatched">True for the rule that gave the project's health now.</param>
internal sealed record ProjectHealthRuleRow(string Text, bool IsMatched);
