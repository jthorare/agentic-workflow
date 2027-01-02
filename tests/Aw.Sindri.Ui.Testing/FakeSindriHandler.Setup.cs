using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Sindri.Contracts.Setup;
using Aw.Sindri.Ui.Api.Setup;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The setup writes and repo scan of the fake handler (setup-once spec §7.2, first-run spec §3.3).</summary>
internal sealed partial class FakeSindriHandler
{
    private static readonly string[] _setupWrites = [SetupRoutes.Repos, SetupRoutes.Mcp];

    private static bool IsSetupWrite(string path) => _setupWrites.Contains(path, StringComparer.Ordinal);

    private async Task<HttpResponseMessage> SetupWrite(HttpRequestMessage request, string path, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!; // why: HttpClient always sets it on a sent request
        if (string.Equals(path, SetupRoutes.Repos, StringComparison.Ordinal))
        {
            var body = await Body<AddRepoRequest>(request, cancellationToken);
            var answer = server.AddRepoAnswerFor?.Invoke(body) ?? server.AddRepoAnswer;
            return Answer(Counted(await server.AddRepo(uri, body, cancellationToken), answer));
        }

        return Answer(Counted(await server.RegisterMcp(uri, await Body<RegisterMcpRequest>(request, cancellationToken), cancellationToken), server.RegisterMcpAnswer));
    }

    // GET /sindri/setup/repos: hand-written NDJSON so field names stay pinned against SindriApiClient.
    private async Task<HttpResponseMessage> ScanReposRoute(Uri uri, CancellationToken cancellationToken)
    {
        var root = Query(uri, "root");
        var depth = int.TryParse(Query(uri, "depth"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : (int?)null;
        if (server.ScanReposError is { } error)
        {
            await using var items = server.ScanRepos(uri, root, depth, cancellationToken).GetAsyncEnumerator(cancellationToken);
            _ = await items.MoveNextAsync();
            return Answer(error);
        }

        var stream = new ChunkStream();
        _ = Task.Run(async () =>
        {
            await foreach (var line in server.ScanRepos(uri, root, depth, cancellationToken))
            {
                if (line.IsSuccess && line.Value.Row is { } row)
                {
                    stream.Send(Encoding.UTF8.GetBytes(ScanRowJson(row) + "\n"));
                }
                else if (line.IsSuccess && line.Value.End is { } end)
                {
                    stream.Send(Encoding.UTF8.GetBytes(ScanEndJson(end) + "\n"));
                }
            }

            stream.End();
        }, cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) { Headers = { { "Content-Type", "application/x-ndjson" } } } };
    }

    private static string ScanRowJson(RepoScanRowView row) => string.Create(CultureInfo.InvariantCulture,
        $$"""{"path":{{JsonEncoded(row.Path)}},"host":{{JsonEncoded(row.Host)}},"slug":{{JsonEncoded(row.Slug)}},"known":{{Bool(row.Known)}},"inProfile":{{Bool(row.InProfile)}},"worktrees":{{row.Worktrees}}}""");

    private static string ScanEndJson(RepoScanEndView end) => string.Create(CultureInfo.InvariantCulture,
        $$"""{"done":{{Bool(end.Done)}},"folders":{{end.Folders}},"repos":{{end.Repos}},"knownFailed":{{Bool(end.KnownFailed)}}}""");

    private static string JsonEncoded(string? value) => value is null ? "null" : $"\"{JsonEncodedText.Encode(value)}\"";
}
