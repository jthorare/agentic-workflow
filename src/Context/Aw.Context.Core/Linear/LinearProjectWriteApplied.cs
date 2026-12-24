namespace Aw.Context.Core.Linear;

/// <summary>Linear created or changed the project. Nothing is written to the store: the projects feed's next tick stores it.</summary>
/// <param name="Project">The project as Linear answered after the write.</param>
public sealed record LinearProjectWriteApplied(LinearProjectView Project) : LinearProjectWriteOutcome
{
    /// <summary>True when Linear gave no answer to the send and only the re-read found the write; false when Linear answered it directly.</summary>
    public bool FoundOnReread { get; init; }
}
