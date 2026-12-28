namespace Aw.Sindri.Core.Memory;

/// <summary>Where a fact came from. Every part is optional.</summary>
/// <param name="Workflow">The workflow instance that wrote it, or null.</param>
/// <param name="Run">The agent run that wrote it, or null.</param>
/// <param name="Item">The item it was written for, or null.</param>
/// <param name="Session">The agent session that wrote it, or null.</param>
public sealed record MemoryProvenance(string? Workflow, string? Run, string? Item, string? Session)
{
    /// <summary>Gets a provenance with no part set.</summary>
    public static MemoryProvenance None { get; } = new(Workflow: null, Run: null, Item: null, Session: null);

    /// <summary>Gets the scope the fact belongs to (for example a repo key or "user"), or null for a fact written before scopes existed. With <see cref="ContentHash"/> it is the exact-duplicate key.</summary>
    public string? Scope { get; init; }

    /// <summary>Gets how far the text is trusted, or null for a fact written before trust levels existed (read as <see cref="MemoryTrustLevel.AgentWritten"/>).</summary>
    public MemoryTrustLevel? TrustLevel { get; init; }

    /// <summary>Gets the harness the text was imported from (claude, codex, cursor, antigravity), or null.</summary>
    public string? Provider { get; init; }

    /// <summary>Gets the file the text was imported from, or null.</summary>
    public string? SourcePath { get; init; }

    /// <summary>Gets the <see cref="MemoryContentHash.Of"/> value of the text, or null. The writer computes it; the store trusts it as the exact-duplicate key and does not recheck it against the text.</summary>
    public string? ContentHash { get; init; }
}
