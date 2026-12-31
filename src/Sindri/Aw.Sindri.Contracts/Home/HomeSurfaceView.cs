namespace Aw.Sindri.Contracts.Home;

/// <summary>One place that asks for a decision.</summary>
/// <param name="Source">The source's name ('workflow-questions'); the page never prints it.</param>
/// <param name="Ref">That source's own id for the decision.</param>
public sealed record HomeSurfaceView(string Source, string Ref);
