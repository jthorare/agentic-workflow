namespace Aw.Sindri.Ui.ViewModels.Context.Concepts;

/// <summary>The concept layer (continued): the flat row list the view draws, the tiles grouped into sections (#2976).</summary>
internal sealed partial class ConceptLayerViewModel
{
    /// <summary>What the list draws: section headers, concept tiles and the "+N more" line. Items are <see cref="ConceptTileViewModel"/>, <see cref="ConceptHeaderRow"/> or <see cref="ConceptMoreRow"/>.</summary>
    public IReadOnlyList<object> Rows => throw new NotSupportedException("Rows is not built yet (#2976).");
}
