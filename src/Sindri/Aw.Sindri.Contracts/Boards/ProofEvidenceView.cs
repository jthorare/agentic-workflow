namespace Aw.Sindri.Contracts.Boards;

/// <summary>Where the file behind a comparison is.</summary>
/// <param name="Ref">The reference the proof holds.</param>
/// <param name="Root">The folder of the proof's files.</param>
/// <param name="Path">The file's full path, or null when Sindri doesn't keep it.</param>
public sealed record ProofEvidenceView(string Ref, string Root, string? Path = null);
