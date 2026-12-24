namespace Aw.Context.Core.Linear;

/// <summary>Linear took the status update.</summary>
/// <param name="Update">The update as Linear answered after the write.</param>
/// <param name="Stored">True when the row is in <see cref="ILinearProjectUpdateStore"/>, so a read shows it now; false when the store failed (SND-LINEAR-013: the feed's next tick stores it).</param>
public sealed record LinearProjectUpdatePosted(LinearProjectUpdateRow Update, bool Stored) : LinearProjectWriteOutcome
{
    /// <summary>True when Linear gave no answer to the send and only the re-read found the update; false when Linear answered it directly.</summary>
    public bool FoundOnReread { get; init; }
}
