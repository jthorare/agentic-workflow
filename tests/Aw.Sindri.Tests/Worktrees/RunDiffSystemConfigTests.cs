using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The run diff applies a content filter that only the system git config sets.</summary>
[Lane(TestLane.Integration)]
[Collection(ProcessEnvironment.Name)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class RunDiffSystemConfigTests
{
    private const string Variable = "GIT_CONFIG_SYSTEM";
    private const string Clean = "sed s/local/saved/";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("empty")]
    [InlineData("published")]
    [InlineData("changed paths")]
    public async Task A_touched_filtered_file_is_no_change(string read)
    {
        using var repo = await TempGitRepo.Create();
        var head = await Commit(repo);
        File.SetLastWriteTimeUtc(Path.Combine(repo.Path, "a.txt"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var system = Path.Combine(repo.Path, "..", "system.gitconfig");
        await File.WriteAllTextAsync(system, $"[filter \"test\"]\n\tclean = {Clean}\n", Token);
        var before = Environment.GetEnvironmentVariable(Variable);
        Environment.SetEnvironmentVariable(Variable, system);
        try
        {
            await AssertNoChange(read, repo.Path, head);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, before);
        }
    }

    // a.txt reads "local" on disk and is stored as "saved", as a system-wide filter would keep it
    private static async Task<string> Commit(TempGitRepo repo)
    {
        _ = Directory.CreateDirectory(Path.Combine(repo.Path, ".git", "info"));
        await File.WriteAllTextAsync(Path.Combine(repo.Path, ".git", "info", "attributes"), "*.txt filter=test\n", Token);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "a.txt"), "local\n", Token);
        _ = await repo.Git("-c", "filter.test.clean=" + Clean, "add", "a.txt");
        _ = await repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "a");
        return await repo.Git("rev-parse", "HEAD");
    }

    private static async Task AssertNoChange(string read, string path, string head)
    {
        var diff = new GitRunDiff();
        switch (read)
        {
            case "empty":
                Assert.True((await diff.IsEmpty(path, head, Token)).Value);
                break;
            case "published":
                Assert.False((await diff.IsUnpublished(path, head, Token)).Value);
                break;
            default:
                Assert.Empty((await diff.ChangedPaths(path, head, Token)).Value);
                break;
        }
    }
}
