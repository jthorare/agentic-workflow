namespace Aw.Sindri.Ui.Api.Setup;

/// <summary>The closing line of GET /sindri/setup/repos (first-run spec §3.3).</summary>
internal sealed record RepoScanEndView(bool Done, int Folders, int Repos, bool KnownFailed);
