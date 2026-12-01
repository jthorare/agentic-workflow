namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>An opened concept's Map tab (<see cref="ContextPageViewModel"/>, continued; #4830). Stub: the tab is not built yet.</summary>
internal sealed partial class ContextPageViewModel
{
    /// <summary>Gets the newest read for the Map tab; complete when none runs.</summary>
    internal Task ConceptMapRead => Task.CompletedTask;

    // The concept's cut map.
    internal Task ReadConceptMap(CancellationToken cancellationToken) => throw new NotSupportedException();
}
