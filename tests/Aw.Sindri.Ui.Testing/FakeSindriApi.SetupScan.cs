using System.Runtime.CompilerServices;
using Aw.Kernel;
using Aw.Sindri.Contracts.Setup;
using Aw.Sindri.Ui.Api.Setup;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The repo scan of the fake (GET /sindri/setup/repos, first-run spec §3.3).</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<(string? Root, int? Depth)> _scanCalls = [];

    /// <summary>Rows streamed by GET /sindri/setup/repos, in order.</summary>
    public IReadOnlyList<RepoScanRowView> ScanReposRows { get; set; } = [];

    /// <summary>Closing counts streamed after <see cref="ScanReposRows"/>; null derives from the rows.</summary>
    public RepoScanEndView? ScanReposEnd { get; set; }

    /// <summary>When set, GET /sindri/setup/repos answers this error before any row.</summary>
    public RouteAnswer? ScanReposError { get; set; }

    /// <summary>Optional pause before row index i, so a test can observe streaming or cancel mid-scan.</summary>
    public Func<int, CancellationToken, Task>? BeforeScanRow { get; set; }

    /// <summary>When true the stream ends without its closing line, as a cut connection leaves it.</summary>
    public bool ScanReposDropEnd { get; set; }

    /// <summary>When true a cancelled scan still yields what it had: rows already on the wire when the caller stopped.</summary>
    public bool ScanReposIgnoresCancel { get; set; }

    /// <summary>Every (root, depth) scan request seen, in order.</summary>
    public IReadOnlyList<(string? Root, int? Depth)> ScanCalls { get { lock (_gate) { return [.. _scanCalls]; } } }

    public async IAsyncEnumerable<Result<RepoScanLineView>> ScanRepos(Uri api, string? root, int? depth, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Keep(_scanCalls, (root, depth));
        if (NotReceived<RepoScanLineView>(api) is { } unanswered)
        {
            yield return unanswered;
            yield break;
        }

        if (ScanReposError is { } error)
        {
            yield return Answer<RepoScanLineView>(api, SetupRoutes.Repos, error);
            yield break;
        }

        var rows = ScanReposRows;
        for (var i = 0; i < rows.Count; i++)
        {
            if (BeforeScanRow is { } pause)
            {
                await pause(i, cancellationToken).ConfigureAwait(false);
            }

            if (!ScanReposIgnoresCancel)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            yield return new RepoScanLineView(rows[i], End: null);
        }

        if (ScanReposDropEnd)
        {
            yield break;
        }

        var end = ScanReposEnd ?? new RepoScanEndView(Done: true, Folders: rows.Count, Repos: rows.Count, KnownFailed: false);
        yield return new RepoScanLineView(Row: null, End: end);
    }
}
