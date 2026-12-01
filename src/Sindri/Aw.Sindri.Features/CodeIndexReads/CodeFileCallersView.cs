using Aw.CodeIndex.Core.Facade;

namespace Aw.Sindri.Features.CodeIndexReads;

/// <summary>The answer to callers of files (GET /sindri/code-index/file-callers): the calls into the given files from outside them, in the order of the given paths.</summary>
/// <param name="Stamp">Which index answered.</param>
/// <param name="Rows">The calls; at most the per-file cap for each given file.</param>
/// <param name="UnresolvedCount">Calls of the files' symbols that resolved to nothing, summed.</param>
/// <param name="Truncated">True when a file had more rows than the cap or a symbol had more callers than the facade returns.</param>
public sealed record CodeFileCallersView(AnswerStamp Stamp, IReadOnlyList<CodeFileCallerRow> Rows, int UnresolvedCount, bool Truncated);
