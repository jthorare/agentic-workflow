using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Skills;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Ledger;

/// <summary>'workflow' and 'workflow_revision' in ledger.db against the store contract, on a fresh file.</summary>
[Lane(TestLane.Integration)]
public sealed class SqliteWorkflowStoreContractTests : WorkflowStoreContract, IDisposable
{
    private readonly TempHome _home = new();
    private readonly List<LedgerDatabase> _databases = [];

    public void Dispose()
    {
        foreach (var database in _databases)
        {
            database.Dispose();
        }

        _home.Dispose();
    }

    protected override IWorkflowStore Create()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), clock);
        _databases.Add(database);
        return new SqliteWorkflowStore(database, clock);
    }

    /// <summary>Two saves on the same base revision race: one wins and the other gets the stale-revision code, never a busy or ledger error.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Two_concurrent_saves_on_one_base_revision_give_one_winner_and_a_stale_conflict()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = Create();
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        _ = (await store.Create(id, WorkflowSlug.From("race"), Spec("one"), "owner", ct)).Value;

        var results = await Task.WhenAll(
            Task.Run(async () => await store.Save(id, 1, Spec("left"), "session:a", ct), ct),
            Task.Run(async () => await store.Save(id, 1, Spec("right"), "session:b", ct), ct));

        var loser = Expect.Only(results.Where(static r => r.IsError).ToList());
        Expect.Equal(SindriErrors.GraphStaleRevision.Code, loser.Error.Code);
        Expect.Equal(2, (await store.Get(id, ct)).Value.LatestRevision);
    }

    /// <summary>A grant applies to exactly one active target, survives a reopen, and disappears on revocation.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Skill_push_tracks_revision_node_repo_and_folder()
    {
        var ct = TestContext.Current.CancellationToken;
        var workflows = Create();
        var store = (ISkillPushStore)workflows;
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var first = (await workflows.Create(id, WorkflowSlug.From("push"), Spec("one"), "owner", ct)).Value;
        _ = (await workflows.Activate(id, 1, ct)).Value;
        Assert.False((await store.Approved((id, 1), "fix", "web", "sha", ct)).Value);
        Assert.Equal(0, (await store.Grant(first with { SpecHash = "wrong" }, "fix", "web", "sha", ct)).Value);
        Assert.Equal(1, (await store.Grant(first, "fix", "web", "sha", ct)).Value);
        store = (ISkillPushStore)Create();
        Assert.True((await store.Approved((id, 1), "fix", "web", "sha", ct)).Value);
        Assert.False((await store.Approved((id, 1), "other", "web", "sha", ct)).Value);
        Assert.False((await store.Approved((id, 1), "fix", "elsewhere", "sha", ct)).Value);
        Assert.False((await store.Approved((id, 1), "fix", "web", "changed", ct)).Value);
        var other = WorkflowId.From("WF-00000000000000000000000000000002");
        _ = (await workflows.Create(other, WorkflowSlug.From("other"), Spec("one"), "owner", ct)).Value;
        _ = (await workflows.Activate(other, 1, ct)).Value;
        Assert.False((await store.Approved((other, 1), "fix", "web", "sha", ct)).Value);
        _ = (await workflows.Save(id, 1, Spec("two"), "owner", ct)).Value;
        _ = (await workflows.Activate(id, 2, ct)).Value;
        Assert.False((await store.Approved((id, 1), "fix", "web", "sha", ct)).Value);
        Assert.False((await store.Approved((id, 2), "fix", "web", "sha", ct)).Value);
        _ = (await workflows.Activate(id, 1, ct)).Value;
        Task<Result<int>> revoking;
        using (await store.PushTurn(id, "fix", ct))
        {
            revoking = ((ISkillPushStore)workflows).Revoke(id, "fix", ct).AsTask();
            Assert.False(revoking.IsCompleted);
            Assert.True((await store.Approved((id, 1), "fix", "web", "sha", ct)).Value);
        }

        Assert.Equal(1, (await revoking).Value);
        Assert.False((await store.Approved((id, 1), "fix", "web", "sha", ct)).Value);
    }

    /// <summary>Files beneath the skill count, including helper scripts. An old loaded SKILL.md cannot be granted.</summary>
    [Fact]
    public void Skill_push_detects_nested_script_changes()
    {
        var store = (ISkillPushStore)Create();
        var folder = Path.Combine(_home.Path, "review");
        _ = Directory.CreateDirectory(Path.Combine(folder, "scripts"));
        var path = Path.Combine(folder, "block.yaml");
        var original = File.ReadAllText(Path.Combine(SkillFixtures.Folder, "review", "block.yaml"));
        File.WriteAllText(path, original.Replace("pushes: false", "pushes: true", StringComparison.Ordinal));
        var markdown = Path.Combine(folder, "SKILL.md");
        File.Copy(Path.Combine(SkillFixtures.Folder, "review", "SKILL.md"), markdown);
        var block = Assert.Single(SkillManifestLoader.Load(_home.Path).Loaded);
        var before = store.FolderSha(block).Value;
        File.WriteAllText(Path.Combine(folder, "scripts", "test.sh"), "changed");
        Assert.NotEqual(before, store.FolderSha(block).Value, StringComparer.Ordinal);
        File.WriteAllText(path, original);
        Assert.True(store.FolderSha(block).IsError);
        File.WriteAllText(path, original.Replace("pushes: false", "pushes: true", StringComparison.Ordinal));
        File.WriteAllText(markdown, "changed");
        Assert.True(store.FolderSha(block).IsError);
    }

    [Fact]
    public async Task Skill_push_rejects_a_fifo_without_waiting_for_a_writer()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "mkfifo is not available");
        var store = (ISkillPushStore)Create();
        var folder = Directory.CreateDirectory(Path.Combine(_home.Path, "review")).FullName;
        foreach (var file in new[] { "block.yaml", "SKILL.md" })
        {
            File.Copy(Path.Combine(SkillFixtures.Folder, "review", file), Path.Combine(folder, file));
        }

        var block = Assert.Single(SkillManifestLoader.Load(_home.Path).Loaded);
        var ct = TestContext.Current.CancellationToken;
        using var pipe = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("mkfifo", [Path.Combine(folder, "pipe")]) { UseShellExecute = false })
            ?? throw new InvalidOperationException("mkfifo did not start");
        await pipe.WaitForExitAsync(ct);
        Assert.Equal(0, pipe.ExitCode);
        var result = await Task.Run(() => store.FolderSha(block), ct).WaitAsync(TimeSpan.FromSeconds(5), ct);
        Assert.True(result.IsError);
    }

    private static GraphSpec Spec(string name) =>
        new(Version: 1, Name: name, Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("daily"), "schedule", Title: null, new JsonObject { ["cron"] = "0 7 * * 1-5" })], Edges: []);
}
