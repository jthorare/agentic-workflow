namespace Aw.Sindri.Core.Home;

/// <summary>One place a decision shows up (issue 5250): the source that reported it and that source's own id for it.</summary>
/// <param name="Source">The source's name, as its health row names it ('workflow-questions', 'aw-meta', 'reviews', 'boards', 'skill-sessions').</param>
/// <param name="Ref">The source's own id for the decision there: a needs-you row id, a launch id, a card id, 'q12'.</param>
public sealed record HomeSurface(string Source, string Ref);
