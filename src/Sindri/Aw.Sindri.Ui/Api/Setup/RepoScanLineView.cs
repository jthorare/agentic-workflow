namespace Aw.Sindri.Ui.Api.Setup;

/// <summary>One NDJSON frame of GET /sindri/setup/repos: either a found checkout or the closing counts.</summary>
internal sealed record RepoScanLineView(RepoScanRowView? Row, RepoScanEndView? End);
