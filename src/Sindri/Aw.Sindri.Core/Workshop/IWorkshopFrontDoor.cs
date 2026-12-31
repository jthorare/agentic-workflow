namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: reads the owner-only proxy cookie bootstrap handoff for an active workshop run.</summary>
public interface IWorkshopFrontDoor
{
    /// <summary>Reads the active front-door and bootstrap URLs for <paramref name="id"/>, or null when the run has no active proxy.</summary>
    /// <param name="id">The run's id.</param>
    /// <returns>The handoff URLs, or null.</returns>
    public WorkshopFrontDoor? ReadFrontDoor(WorkshopRunId id);
}
