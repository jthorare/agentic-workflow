namespace Aw.Sindri.Contracts.Context;

/// <summary>An unmapped path with its file count.</summary>
/// <param name="Path">Path, as served.</param>
/// <param name="Files">Files, as served.</param>
public sealed record UnmappedPath(
    string Path,
    int Files);
