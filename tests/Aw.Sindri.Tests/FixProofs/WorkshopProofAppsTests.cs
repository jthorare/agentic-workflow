using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Host.Workshop;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Workflow.Effects;
using Aw.Sindri.Tests.Workshop;
using Aw.Workshop.Core;
using Aw.Workshop.Features;
using Aw.Workshop.Infrastructure;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>Real commits, approval and HTTP server. A dirty checkout must not change either page.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopProofAppsTests
{
    private const string Plan = """{"version":1,"steps":[{"name":"web","kind":"server","run":["python3","-m","http.server","{port}","--bind","127.0.0.1"],"ready":"/"}]}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_approved_commits_start_and_each_server_stops_with_its_checkout()
    {
        using var rig = await WorkshopRig.Create();
        await using var runs = new RunnerRig();
        var runner = runs.Runner(processes: OperatingSystem.IsMacOS() ? new PsWorkshopProcesses(new MacToolRunner(TimeSpan.FromSeconds(5)), OwnUid.Read(), WorkshopAnswers.Open) : runs.Processes);
        var folder = rig.Repo.Path;
        WorkshopRig.Write(folder, Plan);
        var before = await Commit(rig.Repo, "broken");
        var after = await Commit(rig.Repo, "fixed");
        await File.WriteAllTextAsync(Path.Combine(folder, "index.html"), "dirty", Token);
        using var approvals = new FileWorkshopApprovals(runs.Outside);
        var files = new FileWorkshopFiles();
        var starts = new WorkshopStarts(files, new GitWorkshopOrigins(), approvals, runner);
        var apps = new WorkshopProofApps(rig.Worktrees(WorkshopRig.Human()), starts, runner, new FakeSindriHome(runs.Outside), TimeProvider.System);

        Assert.Equal(WorkshopErrors.WorkshopNotApproved.Code, (await apps.Start(folder, before, Token)).Error.Code);
        var plan = (await files.Read(folder, Token)).Value;
        _ = (await approvals.Keep(new WorkshopApproval("demo", files.Normal(folder), plan.Hash, KnownInstants.Epoch, "human:cli"), Token)).Value;
        using var client = new HttpClient();
        foreach (var (commit, page) in new[] { (before, "broken"), (after, "fixed") })
        {
            var result = await apps.Start(folder, commit, Token);
            Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
            await using (var app = result.Value)
            {
                Assert.True(app.IsReady);
                Assert.Equal(page, await client.GetStringAsync(app.Address, Token));
            }

            Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(runs.Outside, "proofs", "apps")));
        }

        Assert.Equal("dirty", await File.ReadAllTextAsync(Path.Combine(folder, "index.html"), Token));
    }

    private static async Task<string> Commit(TempGitRepo repo, string content)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "index.html"), content, Token);
        _ = await repo.Git("add", ".");
        await TempGitRepo.GitAs(repo.Path, "commit", "-qm", content);
        return await repo.Git("rev-parse", "HEAD");
    }
}
