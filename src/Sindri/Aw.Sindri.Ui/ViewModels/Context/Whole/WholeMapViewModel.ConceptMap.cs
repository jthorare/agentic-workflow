namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>An opened concept's Map tab (<see cref="WholeMapViewModel"/>, continued; #4830). Stub: the tab is not built yet.</summary>
internal sealed partial class WholeMapViewModel
{
    /// <summary>Gets a value indicating whether the Map tab is the chosen one on a concept's list.</summary>
    internal bool IsMapTab => false;

    /// <summary>Gets where the Map tab stands.</summary>
    internal ConceptMapState ConceptMapState => ConceptMapState.None;

    /// <summary>Gets a value indicating whether the Map tab's body shows in the list's place.</summary>
    public bool ShowConceptMap => false;

    /// <summary>Gets the map version of the cut map on screen; empty when none is.</summary>
    internal string ConceptMapVersion => string.Empty;

    /// <summary>Gets where the cut map's nodes and edges sit; null until the layout is done.</summary>
    internal WholeMapGeometry? ConceptMapGeometry => null;

    /// <summary>Completes when the layout of the cut map is done.</summary>
    internal Task ConceptMapLaidOut => Task.CompletedTask;

    /// <summary>Gets the line over the Map tab's canvas.</summary>
    public string ConceptMapText => string.Empty;

    /// <summary>Gets the note under the cut line when the kept nodes have no link among them.</summary>
    public string ConceptMapNote => string.Empty;

    /// <summary>Try again on the Map tab's failure line: the cut map is read again.</summary>
    internal void RetryConceptMap() => throw new NotSupportedException();
}
