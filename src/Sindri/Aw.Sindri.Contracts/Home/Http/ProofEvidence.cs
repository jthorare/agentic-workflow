namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Where the file behind a comparison is on this computer.</summary>
/// <param name="Ref">The reference the proof holds.</param>
/// <param name="Root">The folder of the proof's files; the file is inside it.</param>
/// <param name="Path">The file's full path, or null when Sindri doesn't keep it.</param>
public sealed record ProofEvidence(string Ref, string Root, string? Path);
