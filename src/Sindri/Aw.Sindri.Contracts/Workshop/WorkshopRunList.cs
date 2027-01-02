namespace Aw.Sindri.Contracts.Workshop;

/// <summary>The runs since Sindri started.</summary>
/// <param name="Runs">The runs, oldest first.</param>
public sealed record WorkshopRunList(IReadOnlyList<WorkshopRunView> Runs);
