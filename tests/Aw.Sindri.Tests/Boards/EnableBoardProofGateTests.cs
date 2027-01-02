using System.Net;
using System.Text.Json;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.SkillCatalog;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Missions;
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

    // why not the host's client: the first call compiles the checks of five workflows, which a busy computer can't do in its 10 s
    private static readonly HttpClient _patient = new() { Timeout = TimeSpan.FromSeconds(90) };

    private static readonly Dictionary<string, string> _skills = new(StringComparer.Ordinal) { ["AW_SINDRI_SKILLS_DIR"] = Path.Combine(MissionExampleTests.RepoRoot(), "skills") };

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
    public async Task Without_the_review_skill_the_gate_is_on_and_a_note_says_what_is_missing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(["Build", "Done"], skills: false);

        using var done = JsonDocument.Parse(await Enable(host));

        Assert.Contains(done.RootElement.GetProperty("notes").EnumerateArray(), static n => n.GetString()!.StartsWith("review-2x-01234567 was not made", StringComparison.Ordinal));   // why: a note is always text
        Assert.Contains((await host.App.Services.GetRequiredService<IWorkflowStore>().List(includeArchived: false, ct)).Value, static w => w.Slug.Value == "proof-gate-01234567" && w.ActiveRevision is not null);
    }

    [Fact(Timeout = 120_000)]
    public async Task An_agent_session_and_the_mate_are_refused_and_nothing_is_written()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(["Build", "Done"]);
        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        var head = (await ledger.Head(ct)).Value;

        Assert.Equal(SindriErrors.AuthRefused.Code, (await host.Http.Ask(Post(Route, Body, ItemScenarios.Session("agent")))).Code);
        await ViewScenarios.CatchUp(host, ct);   // the refused call is in the ledger, and the next command waits for the views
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

    private static async Task<GoldenHost> Start(IReadOnlyList<string> columns, string repo = Repo, bool skills = true)
    {
        var host = await GoldenHost.Start(temporary: true, Token, ItemScenarios.ProfileYaml, skills ? _skills : null, extra: static services =>
            _ = services.Replace(ServiceDescriptor.Singleton<IRepoScanTree>(new FakeRepoScanTree("/work").Checkout("/work/demo", $"https://github.com/{Repo}.git")))
                .Replace(ServiceDescriptor.Singleton<IAgentSkills>(new ReviewSkill())));   // why: the real one reads the skills of the computer that runs the test
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Shop", columns, repo), "board.created:" + _board.Value, Token);
        await ViewScenarios.CatchUp(host, Token);
        return host;
    }

    private static async Task<string> Enable(GoldenHost host)
    {
        // the command waits for the views between its steps, and this host moves them only when asked
        var asked = _patient.Ask(Post(new Uri(host.Http.BaseAddress!, Route).AbsoluteUri,   // why: a started host has an address
            Body, JobHost.Human(host)));
        while (!asked.IsCompleted)
        {
            await ViewScenarios.CatchUp(host, Token);
            _ = await Task.WhenAny(asked, Task.Delay(20, Token));
        }

        var answer = await asked;
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        await ViewScenarios.CatchUp(host, Token);
        return answer.Body;
    }

    private static async Task<BoardRow> Board(GoldenHost host) =>
        (await host.App.Services.GetRequiredService<IViewReader>().Get<BoardRow>(ViewNames.Boards, _board.Value, Token)).Value!;

    private static async Task<IReadOnlyList<BoardBindingRow>> Rules(GoldenHost host) =>
        (await host.App.Services.GetRequiredService<IViewReader>().Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, _board.Value, Token)).Value;

    private sealed class ReviewSkill : IAgentSkills
    {
        public bool Installed(string agent, string skill, IReadOnlyList<string> projects, bool sandboxed) => string.Equals(skill, "review", StringComparison.Ordinal);

        public IReadOnlyList<InstalledSkill> List(IReadOnlyList<string> projects) => [new("review", "Reviews a pull request", [])];
    }
}
