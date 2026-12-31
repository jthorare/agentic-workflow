namespace Aw.Sindri.Contracts.Setup;

/// <summary>The closing line of GET /sindri/setup/repos (first-run spec §3.3).</summary>
public sealed record RepoScanEndView(bool Done, int Folders, int Repos, bool KnownFailed);
