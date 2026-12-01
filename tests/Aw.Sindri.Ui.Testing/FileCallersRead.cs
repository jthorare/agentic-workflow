namespace Aw.Sindri.Ui.Testing;

/// <summary>What one file-callers read asked.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="Paths">The files.</param>
/// <param name="PerFile">The per-file cap.</param>
internal sealed record FileCallersRead(string Repo, IReadOnlyList<string> Paths, int PerFile);
