namespace Aw.Sindri.Contracts.Memory.Http;

/// <summary>Where a fact came from. Every part is optional.</summary>
/// <param name="Workflow">The workflow instance that wrote it, or null.</param>
/// <param name="Run">The agent run that wrote it, or null.</param>
/// <param name="Item">The item it was written for, or null.</param>
/// <param name="Session">The agent session that wrote it, or null.</param>
public sealed record MemoryProvenance(string? Workflow, string? Run, string? Item, string? Session)
{
    public string? Scope { get; init; }
    public MemoryTrustLevel? TrustLevel { get; init; }
    public string? Provider { get; init; }
    public string? SourcePath { get; init; }
    public string? ContentHash { get; init; }
}
