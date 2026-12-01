namespace Aw.Sindri.Ui.Api.CodeIndex;

/// <summary>GET /sindri/code-index/file-callers: the calls into the given files from outside them.</summary>
/// <param name="Stamp">Which index answered.</param>
/// <param name="Rows">The calls; at most the per-file cap for each given file.</param>
/// <param name="UnresolvedCount">Calls of the files' symbols that resolved to nothing, summed.</param>
/// <param name="Truncated">True when a file had more rows than the cap.</param>
internal sealed record CodeFileCallersView(CodeIndexStamp Stamp, IReadOnlyList<CodeFileCallerRow> Rows, int UnresolvedCount, bool Truncated);
