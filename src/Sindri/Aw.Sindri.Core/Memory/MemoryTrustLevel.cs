namespace Aw.Sindri.Core.Memory;

/// <summary>How far a fact's text is trusted. Only <see cref="OwnerAuthored"/> facts are written into instruction files.</summary>
public enum MemoryTrustLevel
{
    /// <summary>An agent wrote it, or the file predates trust levels.</summary>
    AgentWritten = 0,

    /// <summary>Read from a harness file the owner did not mark as theirs.</summary>
    Imported = 1,

    /// <summary>The owner wrote it or promoted it by hand.</summary>
    OwnerAuthored = 2,
}
