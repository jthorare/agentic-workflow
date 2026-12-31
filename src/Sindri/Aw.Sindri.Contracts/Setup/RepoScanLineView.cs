namespace Aw.Sindri.Contracts.Setup;

/// <summary>One NDJSON frame of GET /sindri/setup/repos: either a found checkout or the closing counts.</summary>
public sealed record RepoScanLineView(RepoScanRowView? Row, RepoScanEndView? End);
