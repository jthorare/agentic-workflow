using System.Net;
using System.Text.Json;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.CodeIndexReads;

/// <summary>GET /sindri/code-index/file-callers (#4836): the calls into a set of files from files outside the set.</summary>
public sealed class GetCodeFileCallersApiTests
{
    private static readonly CommitSha _commit = CommitSha.From("0123456789abcdef0123456789abcdef01234567");
    private static readonly RepoName _demo = RepoName.From("demo");
    private static readonly string[] _callerNames = ["B.X1", "B.X2", "B.X3"];

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Callers_of_files_skip_callers_inside_the_set()
    {
        await using var host = await CodeIndexScenarios.Start(TestContext.Current.CancellationToken);

        var answer = await host.Http.Ask(Get("/sindri/code-index/file-callers?repo=demo&path=src%2FWorker.cs", ItemScenarios.Human(host)));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        var rows = JsonDocument.Parse(answer.Body).RootElement.GetProperty("rows").EnumerateArray().ToList();
        var only = Assert.Single(rows);
        Assert.Equal(("src/Helper.cs", "Worker.Stop"), (only.GetProperty("caller").GetProperty("file").GetString(), only.GetProperty("callee").GetProperty("name").GetString()));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Callers_of_files_cap_per_file_and_say_truncated()
    {
        var target = Hit("demo:src/A.cs#A.One", "src/A.cs", "A.One");
        var callers = _callerNames.Select(static n => Hit("demo:src/B.cs#" + n, "src/B.cs", n)).ToList();
        var fake = new FakeCodeIndex().WithIndex(_demo, _commit, [target, .. callers])
            .WithEdges(_demo, target.Ref, CallDirection.Callers, unresolved: 2, [.. callers.Select(static c => Edge(c))]);
        await using var host = await Start(fake, TestContext.Current.CancellationToken);

        var answer = await host.Http.Ask(Get("/sindri/code-index/file-callers?repo=demo&path=src%2FA.cs&perFile=2", ItemScenarios.Human(host)));

        var root = JsonDocument.Parse(answer.Body).RootElement;
        Assert.Equal((2, true, 2), (root.GetProperty("rows").GetArrayLength(), root.GetProperty("truncated").GetBoolean(), root.GetProperty("unresolvedCount").GetInt32()));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Callers_of_files_refuse_no_path_with_012()
    {
        await using var host = await CodeIndexScenarios.Start(TestContext.Current.CancellationToken);

        var answer = await host.Http.Ask(Get("/sindri/code-index/file-callers?repo=demo", ItemScenarios.Human(host)));

        Assert.Equal("SND-CODEIDX-012", answer.Code);
    }

    private static async Task<GoldenHost> Start(FakeCodeIndex fake, CancellationToken cancellationToken)
    {
        var host = await GoldenHost.Start(temporary: true, cancellationToken, ItemScenarios.ProfileYaml, extra: services => _ = services.Replace(ServiceDescriptor.Singleton<ICodeIndex>(fake)));
        await ViewScenarios.Approve(host, TestContext.Current.CancellationToken);
        return host;
    }

    private static CallEdge Edge(SymbolHit caller) => new(1, caller, "One", EdgeKind.Calls, EdgeBasis.Syntax, Confidence.Certain, Line: 4, Candidates: 1, Coverage.Full);

    private static SymbolHit Hit(string symbol, string file, string name) => new(SymbolRef.From(symbol), SymbolKind.Method, name, file, StartLine: 1, EndLine: 2, "void " + name + "()", Exported: true);
}
