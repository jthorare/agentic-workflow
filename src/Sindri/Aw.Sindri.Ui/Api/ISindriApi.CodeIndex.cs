using Aw.Kernel;
using Aw.Sindri.Ui.Api.CodeIndex;

namespace Aw.Sindri.Ui.Api;

/// <summary>The code index's read (<see cref="ISindriApi"/>, continued).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/code-index/status: each repo's index state for the Health card. A query; it never carries X-Sindri-After.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The repos' indexes, or the refusal.</returns>
    public Task<Result<CodeIndexStatusView>> CodeIndexStatus(Uri api, CancellationToken cancellationToken);

    /// <summary>GET /sindri/code-index/file-callers: the calls into the given files from files outside them (the Context page's "Called from" line). A query; it never carries X-Sindri-After.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="repo">The repo whose index answers.</param>
    /// <param name="paths">The files whose outside callers are read.</param>
    /// <param name="perFile">The most rows to return for each file.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The calls, or the refusal.</returns>
    public Task<Result<CodeFileCallersView>> FileCallers(Uri api, string repo, IReadOnlyList<string> paths, int perFile, CancellationToken cancellationToken);
}
