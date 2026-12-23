namespace Aw.Sindri.Core.Missions;

/// <summary>The first packet graph or scope rule that failed.</summary>
/// <param name="Rule">The rule's name.</param>
/// <param name="Message">What failed.</param>
/// <param name="Fix">How to fix it.</param>
public sealed record RuleFailure(string Rule, string Message, string? Fix);
