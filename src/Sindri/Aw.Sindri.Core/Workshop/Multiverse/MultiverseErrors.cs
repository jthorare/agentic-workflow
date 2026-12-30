using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Expected errors for the workshop Multiverse 2–3 branch coordinator.</summary>
public static class MultiverseErrors
{
    /// <summary>SND-MV-001: Multiverse requires between 2 and 3 branch worlds.</summary>
    public static readonly ErrorDefinition InvalidWorldCount = new(
        "SND-MV-001",
        ErrorKind.Invalid,
        "A Multiverse session requires 2 to 3 branch worlds.");

    /// <summary>SND-MV-002: duplicate world id in a Multiverse session.</summary>
    public static readonly ErrorDefinition DuplicateWorld = new(
        "SND-MV-002",
        ErrorKind.Conflict,
        "Each Multiverse world must have a unique id.");

    /// <summary>SND-MV-003: no world in the session matches the supplied id.</summary>
    public static readonly ErrorDefinition UnknownWorld = new(
        "SND-MV-003",
        ErrorKind.NotFound,
        "No Multiverse world matches this id.");

    /// <summary>SND-MV-004: replay attempted while paused for a missing semantic target.</summary>
    public static readonly ErrorDefinition SessionPaused = new(
        "SND-MV-004",
        ErrorKind.Conflict,
        "Multiverse replay is paused because a semantic target was missing; resume before dispatching more actions.");

    /// <summary>SND-MV-005: semantic target has no locator fields.</summary>
    public static readonly ErrorDefinition EmptyTarget = new(
        "SND-MV-005",
        ErrorKind.Invalid,
        "Semantic target must specify at least one locator (testId, ARIA role/name, appKey, or CSS selector).");
}
