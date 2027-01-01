namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>The runs since Sindri started.</summary>
/// <param name="Runs">The runs, oldest first.</param>
internal sealed record WorkshopRunList(IReadOnlyList<WorkshopRunView> Runs);
