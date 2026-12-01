using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.CodeIndexReads;

/// <summary>The callers of every symbol the given files define, from files outside the given set (GET /sindri/code-index/file-callers?repo=&amp;path=&amp;path=&amp;perFile=).</summary>
/// <param name="Repo">The repo the paths belong to.</param>
/// <param name="Paths">Repo-relative paths, 1 to 200; a caller in one of them is not 'outside'.</param>
/// <param name="PerFile">Most rows kept per given file, 1 to 100 (default 20).</param>
public sealed record GetCodeFileCallersRequest(string Repo, IReadOnlyList<string> Paths, int PerFile = 20) : IQuery<CodeFileCallersView>;
