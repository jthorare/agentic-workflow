namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>Mark all read on the list (<see cref="NeedsYouViewModel"/>, continued; #6591).</summary>
internal sealed partial class NeedsYouViewModel
{
    /// <summary>True while a row on screen says "new": only then is there something for Mark all read to do.</summary>
    internal bool HasNewRows { get; private set => Set(ref field, value); }

    /// <summary>Takes the word "new" off the rows on screen; the others keep it.</summary>
    /// <param name="everyRow">True in the inbox, which shows the rows past Home's cap too.</param>
    internal void MarkAllSeen(bool everyRow = false) => Seen.MarkAllSeen(everyRow ? Seen.Rows : Rows);

    private void FollowNewWords() => HasNewRows = Rows.Any(static r => r.HasNewWord);
}
