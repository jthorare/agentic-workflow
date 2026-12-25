namespace Aw.Sindri.Ui.Api.Setup;

/// <summary>One NDJSON frame of GET /sindri/setup/repos: either a found checkout or the closing counts.</summary>
/// <param name="Row">The found checkout, or null on the closing line.</param>
/// <param name="End">The closing counts, or null on a checkout line.</param>
internal sealed record RepoScanLineView(RepoScanRowView? Row, RepoScanEndView? End);
