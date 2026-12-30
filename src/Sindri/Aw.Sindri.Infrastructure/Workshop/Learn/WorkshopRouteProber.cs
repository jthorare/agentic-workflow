using System.Net;
using Aw.Sindri.Core.Workshop.Learn;

namespace Aw.Sindri.Infrastructure.Workshop.Learn;

/// <summary>Probes only the open server. WorkshopAnswers follows no redirects, sends no cookies and uses no system proxy.</summary>
/// <param name="store">The proofs of the last completed pass.</param>
internal sealed class WorkshopRouteProber(WorkshopFactStore store) : IWorkshopRouteProber
{
    public IReadOnlyList<LearnedRouteFact> Read(string worktree) => store.Read(new RepoFolder(RealPath.Normal(worktree)));

    public async Task Probe(string worktree, Uri origin, string? directory, CancellationToken cancellationToken)
    {
        CheckOrigin(origin);
        cancellationToken.ThrowIfCancellationRequested();
        var repo = new RepoFolder(RealPath.Normal(worktree));
        var hashes = new Dictionary<string, string?>(StringComparer.Ordinal);
        var facts = new List<LearnedRouteFact>();
        foreach (var (path, files) in WorkshopRouteSources.Discover(repo, directory).DistinctBy(static r => r.Path, StringComparer.Ordinal).Take(32))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sources = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var file in files)
            {
                if (WorkshopFactStore.Hash(repo, file, hashes) is { } hash)
                {
                    sources.Add(file, hash);
                }
            }

            if (sources.Count == files.Length && await WorkshopAnswers.Status(new Uri(origin, path), cancellationToken).ConfigureAwait(false) is >= 200 and < 300)
            {
                facts.Add(new LearnedRouteFact(path, RouteFactState.Proven, sources));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        store.Save(repo, [.. facts]);
    }

    private static void CheckOrigin(Uri origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if (!origin.IsAbsoluteUri || origin.Scheme is not ("http" or "https") || origin.UserInfo.Length != 0 || !string.Equals(origin.PathAndQuery, "/", StringComparison.Ordinal) || origin.Fragment.Length != 0
            || !IPAddress.TryParse(origin.IdnHost, out var address) || !IPAddress.IsLoopback(address))
        {
            throw new ArgumentException("Expected a numeric loopback HTTP origin.", nameof(origin));
        }
    }
}
