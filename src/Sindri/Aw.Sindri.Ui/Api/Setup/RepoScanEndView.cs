namespace Aw.Sindri.Ui.Api.Setup;

/// <summary>The closing line of GET /sindri/setup/repos (first-run spec §3.3).</summary>
/// <param name="Done">Always true when the walk ended.</param>
/// <param name="Folders">How many folders the walk looked at.</param>
/// <param name="Repos">How many repos it listed.</param>
/// <param name="KnownFailed">True when the GitHub read behind known failed, so no row came pre-ticked.</param>
internal sealed record RepoScanEndView(bool Done, int Folders, int Repos, bool KnownFailed);
