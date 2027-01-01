using Aw.Context.Core.ConceptSynthesis;

namespace Aw.Context.Features.SyncSources;

/// <summary>The neighbour lists of the last grouping, kept for as long as the process runs: a restart compares all records once more. A few MB for 25,000 records.</summary>
internal sealed class LastNeighbours
{
    /// <summary>The lists, or null before the first grouping. They fit any store: a list is used only for a record whose vector is the same.</summary>
    public NeighbourLists? Lists { get; set; }
}
