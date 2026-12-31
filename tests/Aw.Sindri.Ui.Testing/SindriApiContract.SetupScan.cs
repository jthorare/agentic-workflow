using System.Net;
using Aw.Kernel;
using Aw.Sindri.Contracts.Setup;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The contract (<see cref="SindriApiContract"/>, continued): GET /sindri/setup/repos NDJSON stream (first-run spec §3.3).</summary>
public abstract partial class SindriApiContract
{
    [Fact]
    public async Task ScanRepos_streams_rows_in_order_followed_by_the_closing_counts()
    {
        var first = new RepoScanRowView("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 2);
        var second = new RepoScanRowView("/work/local", Host: null, Slug: null, Known: false, InProfile: true, Worktrees: 0);
        var end = new RepoScanEndView(Done: true, Folders: 14, Repos: 2, KnownFailed: false);
        var server = new FakeSindriApi { ScanReposRows = [first, second], ScanReposEnd = end };

        var seen = new List<RepoScanLineView>();
        await foreach (var line in Reach(server).ScanRepos(_api, "~/repos", 2, Token))
        {
            Expect.True(line.IsSuccess);
            seen.Add(line.Value);
        }

        Expect.Sequence([new RepoScanLineView(first, End: null), new RepoScanLineView(second, End: null), new RepoScanLineView(Row: null, End: end)], seen);
        Expect.Sequence([("~/repos", 2)], server.ScanCalls);
    }

    [Fact]
    public async Task ScanRepos_refusal_arrives_as_the_apis_error_code_and_kind()
    {
        var server = new FakeSindriApi
        {
            ScanReposError = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-SETUP-008", "couldn't read /tmp: outside your home folder"),
        };

        var lines = new List<Result<RepoScanLineView>>();
        await foreach (var line in Reach(server).ScanRepos(_api, "/tmp", depth: null, Token))
        {
            lines.Add(line);
        }

        Expect.Equal(1, lines.Count);
        Expect.Equal(("SND-SETUP-008", ErrorKind.Invalid), (lines[0].Error.Code, lines[0].Error.Kind));
    }

    [Fact]
    public async Task ScanRepos_when_sindri_is_down_returns_unreachable()
    {
        var server = new FakeSindriApi();
        server.GoDown();

        var lines = new List<Result<RepoScanLineView>>();
        await foreach (var line in Reach(server).ScanRepos(_api, root: null, depth: null, Token))
        {
            lines.Add(line);
        }

        Expect.Equal(1, lines.Count);
        Expect.Equal("SND-UI-002", lines[0].Error.Code);
    }
}
