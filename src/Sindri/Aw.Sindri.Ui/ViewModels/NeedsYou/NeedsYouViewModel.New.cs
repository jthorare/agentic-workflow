namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>Mark all read on the list (<see cref="NeedsYouViewModel"/>, continued; #6591).</summary>
internal sealed partial class NeedsYouViewModel
{
    /// <summary>True while a row on screen says "new": only then is there something for Mark all read to do.</summary>
    internal bool HasNewRows => !IsEmpty;

    /// <summary>Takes the word "new" off the rows on screen.</summary>
    /// <param name="everyRow">True in the inbox, which shows the rows past Home's cap too.</param>
    internal void MarkAllSeen(bool everyRow = false) => Seen.MarkAllSeen();
}
