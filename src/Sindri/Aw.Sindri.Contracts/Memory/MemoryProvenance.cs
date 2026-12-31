namespace Aw.Sindri.Contracts.Memory;

/// <summary>Where a fact came from. Every part is optional.</summary>
/// <param name="Workflow">The workflow instance that wrote it, or null.</param>
/// <param name="Run">The agent run that wrote it, or null.</param>
/// <param name="Item">The item it was written for, or null.</param>
/// <param name="Session">The agent session that wrote it, or null.</param>
/// <param name="Scope">The scope the fact belongs to, or null.</param>
/// <param name="TrustLevel">How far the text is trusted, or null.</param>
/// <param name="Provider">The harness the text was imported from, or null.</param>
/// <param name="SourcePath">The file the text was imported from, or null.</param>
/// <param name="ContentHash">The hash of the text, or null.</param>
public sealed record MemoryProvenance(
    string? Workflow,
    string? Run,
    string? Item,
    string? Session,
    string? Scope = null,
    string? TrustLevel = null,
    string? Provider = null,
    string? SourcePath = null,
    string? ContentHash = null);
