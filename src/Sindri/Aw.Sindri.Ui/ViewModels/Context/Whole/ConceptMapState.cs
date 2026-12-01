namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>Where an opened concept's Map tab stands (#4830).</summary>
internal enum ConceptMapState
{
    /// <summary>The Map tab is not chosen.</summary>
    None,

    /// <summary>The map is read or laid out; the loading line shows.</summary>
    Loading,

    /// <summary>The cut map is laid out and drawn.</summary>
    Ready,

    /// <summary>The read failed, or the answer held no cut map: the failure line with Try again shows.</summary>
    Failed,

    /// <summary>The server answered no node to draw.</summary>
    Empty,
}
