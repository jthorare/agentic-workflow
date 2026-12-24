namespace Aw.Sindri.Ui.Api.Home;

/// <summary>One place that asks for a decision.</summary>
/// <param name="Source">The source's name ('workflow-questions'); the page never prints it.</param>
/// <param name="Ref">That source's own id for the decision.</param>
internal sealed record HomeSurfaceView(string Source, string Ref);
