namespace Aw.Sindri.Ui.Api.CodeIndex;

/// <summary>Which index answered a code-index read.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="State">The index state, as served.</param>
internal sealed record CodeIndexStamp(string Repo, string State);
