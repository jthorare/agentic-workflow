using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047, done when: a page server with an API behind it starts from two worktrees of one repo at once, answers on two ports, and stops with no process left.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkshopSampleTests
{
    [Fact]
    public async Task The_sample_app_runs_from_two_worktrees_at_once_after_one_approval()
    {
        using var rig = await WorkshopRig.Create();
        await using var runs = new RunnerRig();
        using var http = new HttpClient();
        var runner = runs.Runner();
        string[] trees = [await rig.Worktree("one"), await rig.Worktree("two")];
        foreach (var tree in trees)
        {
            Copy(Path.Combine(RepoRoot(), "tests", "fixtures", "workshop", "sample"), tree);
        }

        Assert.Equal(SindriErrors.WorkshopNotApproved.Code, (await rig.Start(runner, trees[0])).Error.Code);
        Assert.Empty(runner.List());
        _ = (await rig.Approve((await rig.Get(worktree: trees[0])).Value.Hash, worktree: trees[0])).Value;

        var started = new[] { (await rig.Start(runner, trees[0])).Value, (await rig.Start(runner, trees[1])).Value };
        var ready = await Task.WhenAll(started.Select(r => RunnerRig.Until(runner, r.Id, WorkshopRunState.Ready)));

        Assert.Equal(4, ready.SelectMany(static r => r.Steps).Select(static s => s.Port).OfType<int>().Distinct().Count());
        Assert.Equal(["<h1>one</h1>", "<h1>two</h1>"], await Task.WhenAll(ready.Select(r => Page(http, r))));
        Assert.Equal("greeting is [setting]", ready[0].Steps[1].Lines[0]);

        _ = (await runner.Stop(ready[0].Id, TestContext.Current.CancellationToken)).Value;
        Assert.Empty(runs.Marked(ready[0].Id));
        Assert.Equal("<h1>two</h1>", await Page(http, ready[1]));

        _ = (await runner.Stop(ready[1].Id, TestContext.Current.CancellationToken)).Value;
        Assert.Empty(runs.Marked(ready[1].Id));
    }

    private static Task<string> Page(HttpClient http, WorkshopRun run) => http.GetStringAsync(new Uri(run.Url ?? "about:blank"), TestContext.Current.CancellationToken);

    private static string RepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AgenticWorkflow.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("AgenticWorkflow.slnx not found above the test assembly");
    }

    private static void Copy(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None }))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target) ?? to);
            File.Copy(file, target, overwrite: true);
        }
    }
}
