using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Personas;

/// <summary>Expected errors for the workshop split-persona coordinator.</summary>
public static class PersonaErrors
{
    /// <summary>SND-PERSONA-001: a persona with this id already exists.</summary>
    public static readonly ErrorDefinition DuplicateId = new(
        "SND-PERSONA-001",
        ErrorKind.Conflict,
        "A persona with this id is already active.");

    /// <summary>SND-PERSONA-002: two personas cannot share the same cookie/storage partition key.</summary>
    public static readonly ErrorDefinition DuplicateStorageKey = new(
        "SND-PERSONA-002",
        ErrorKind.Conflict,
        "Two personas cannot share the same storage partition key.");

    /// <summary>SND-PERSONA-003: no active persona has this id.</summary>
    public static readonly ErrorDefinition NotFound = new(
        "SND-PERSONA-003",
        ErrorKind.NotFound,
        "No active persona matches this id.");

    /// <summary>SND-PERSONA-004: persona fields are invalid or pane capacity is reached.</summary>
    public static readonly ErrorDefinition Invalid = new(
        "SND-PERSONA-004",
        ErrorKind.Invalid,
        "The persona partition configuration is invalid.");
}
