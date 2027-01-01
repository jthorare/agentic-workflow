using System.Net;
using System.Text.Json;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Boards.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>'sindri board enable-proof-gate' over HTTP, with the real workflow checks: what it puts on a board, what it leaves alone and who may run it.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class EnableBoardProofGateTests
{
    private const string Repo = "acme/shop";
    private const string Body = """{"autoMergeProven":true,"requireSweeps":true,"requireLiveAppPack":true,"proofRunner":{"command":["bash","prove.sh"],"mode":"cliStdout"}}""";
    private static readonly BoardId _board = BoardId.From("brd_0123456789abcdef0123456789abcdef");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact(Timeout = 120_000)]
    public async Task The_owner_gets_settings_column_workflows_and_rules_and_the_old_rules_stay()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(["Build", "Ready to merge", "Done"]);
        var old = await host.Http.Ask(Post($"/sindri/boards/{_board.Value}/bindings", """{"column":"Ready to merge","event":"enter","skills":[{"skill":"review","input":"none"}]}""", JobHost.Human(host)));
        Assert.True(old.Status == HttpStatusCode.OK, old.Body);
        await ViewScenarios.CatchUp(host, ct);
        var before = await Rules(host);

        _ = await Enable(host);

        foreach (var rebuilt in new[] { false, true })
        {
            if (rebuilt)
            {
                host.App.Services.GetRequiredService<IProjectorControl>().RequestRebuild();
                await ViewScenarios.CatchUp(host, ct);
            }

            var board = await Board(host);
            Assert.Equal(["Build", "Proof Gate", "Ready to merge", "Done"], board.Columns, StringComparer.Ordinal);
            Assert.True(board.AutoMergeProven);
            Assert.Equal(new BoardClosePolicy(RequireSweeps: true, RequireLiveAppPack: true), board.ClosePolicy);
            Assert.Equal(["bash", "prove.sh"], board.ProofRunner!.Command, StringComparer.Ordinal);
        }

        var rules = await Rules(host);
        Assert.Equivalent(before, rules.Where(r => before.Any(b => b.Id == r.Id)), strict: true);
        Assert.Equal(
            [("Done", "action", "close-proof-01234567"), ("Proof Gate", "enter", "proof-gate-01234567")],
            rules.Where(static r => r.Workflow is not null).Select(static r => (r.Column, r.Event, r.Workflow!.Value.Value)).Order());   // why: the filter leaves only rules with a workflow

        var flows = (await host.App.Services.GetRequiredService<IWorkflowStore>().List(includeArchived: false, ct)).Value.Where(static w => w.Slug.Value.EndsWith("-01234567", StringComparison.Ordinal)).ToList();
        Assert.Equal(["close-proof-01234567", "merge-proven-01234567", "proof-gate-01234567"], flows.Where(static w => w.ActiveRevision is not null).Select(static w => w.Slug.Value).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(5, flows.Count);
    }

    [Fact(Timeout = 120_000)]
    public async Task A_second_run_adds_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(["Build", "Ready to merge", "Done"]);
        _ = await Enable(host);
        var rules = await Rules(host);

        using var again = JsonDocument.Parse(await Enable(host));

        Assert.All(again.RootElement.GetProperty("workflows").EnumerateArray(), static w => Assert.False(w.GetProperty("made").GetBoolean()));
        Assert.All(again.RootElement.GetProperty("rules").EnumerateArray(), static r => Assert.False(r.GetProperty("saved").GetBoolean()));
        Assert.Equivalent(rules, await Rules(host), strict: true);
        Assert.Equal(4, (await Board(host)).Columns.Count);
    }

    [Fact(Timeout = 120_000)]
    public async Task An_agent_session_and_the_mate_are_refused_and_nothing_is_written()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(["Build", "Done"]);
        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        var head = (await ledger.Head(ct)).Value;

        Assert.Equal(SindriErrors.AuthRefused.Code, (await host.Http.Ask(Post(Route, Body, ItemScenarios.Session("agent")))).Code);
        await using (var scope = host.App.Services.CreateAsyncScope())
        {
            using var entered = scope.ServiceProvider.GetRequiredService<ICallerContextAccessor>().Enter(A.Caller().Mate().Build());
            var mate = await scope.ServiceProvider.GetRequiredService<IService<EnableBoardProofGateRequest, EnableBoardProofGateResponse>>().Handle(new EnableBoardProofGateRequest(_board.Value, AutoMergeProven: true), ct);
            Assert.Equal(SindriErrors.AuthRefused.Code, mate.Error.Code);
        }

        string[] writes = [EventTypes.BoardSettingsUpdated, EventTypes.BoardBindingSaved, EventTypes.WorkflowCreated, EventTypes.WorkflowActivated];
        Assert.DoesNotContain((await ledger.ReadAfter(head, 500, ct)).Value, e => writes.Contains(e.Envelope.Type, StringComparer.Ordinal));
    }

    [Fact(Timeout = 120_000)]
    public async Task A_board_whose_repository_is_not_in_the_profile_is_refused_before_anything_is_made()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(["Build", "Done"], repo: "acme/elsewhere");

        Assert.Equal("SND-PROOF-010", (await host.Http.Ask(Post(Route, Body, JobHost.Human(host)))).Code);
        Assert.DoesNotContain((await host.App.Services.GetRequiredService<IWorkflowStore>().List(includeArchived: true, ct)).Value, static w => w.Slug.Value.StartsWith("proof-gate", StringComparison.Ordinal));
    }

    private static string Route => $"/sindri/boards/{_board.Value}/proof-gate";

    private static async Task<GoldenHost> Start(IReadOnlyList<string> columns, string repo = Repo)
    {
        var host = await GoldenHost.Start(temporary: true, Token, ItemScenarios.ProfileYaml, extra: static services =>
            _ = services.Replace(ServiceDescriptor.Singleton<IRepoScanTree>(new FakeRepoScanTree("/work").Checkout("/work/demo", $"https://github.com/{Repo}.git"))));
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Shop", columns, repo), "board.created:" + _board.Value, Token);
        await ViewScenarios.CatchUp(host, Token);
        return host;
    }

    private static async Task<string> Enable(GoldenHost host)
    {
        var answer = await host.Http.Ask(Post(Route, Body, JobHost.Human(host)));
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        await ViewScenarios.CatchUp(host, Token);
        return answer.Body;
    }

    private static async Task<BoardRow> Board(GoldenHost host) =>
        (await host.App.Services.GetRequiredService<IViewReader>().Get<BoardRow>(ViewNames.Boards, _board.Value, Token)).Value!;

    private static async Task<IReadOnlyList<BoardBindingRow>> Rules(GoldenHost host) =>
        (await host.App.Services.GetRequiredService<IViewReader>().Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, _board.Value, Token)).Value;
}
