namespace Aw.Sindri.Core.Boards;

/// <summary>Steps of a card that ran more than once.</summary>
/// <param name="Runs">How many times a step ran again.</param>
/// <param name="AfterRestart">How many of the runs again were in a run continued after a restart; they are not in <paramref name="Runs"/>.</param>
/// <param name="Named">Which steps; empty in the public form.</param>
public sealed record BoardRepeats(int Runs, int AfterRestart, IReadOnlyList<BoardRepeatedStep> Named);
