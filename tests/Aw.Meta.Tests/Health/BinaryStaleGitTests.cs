using Aw.Meta.Features.Health;
using Aw.Meta.Infrastructure.Processes;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Adapters;
using Aw.Meta.Tests.Cli;

namespace Aw.Meta.Tests.Health;

/// <summary>
/// The installed-binary drift check against a real repository: the diff runs from the merge base of the build's commit and origin/main, so
/// only a change origin/main made since the build counts (#4573 review).
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BinaryStaleGitTests : IDisposable
{
    private readonly TempDirectory _directory = new();
    private readonly MetaWorld _world = new();
    private readonly InMemoryInstalledBinaries _binaries = new();

    // aw-meta's own stamp is "unknown" so it never compares; the tests read only judge's verdict.
    private readonly InMemoryBuildInfo _build = new() { Stamp = new("unknown", "unknown", "Linux", "linux-x64") };

    private string Repo => Path.Combine(_directory.Path, "repo");

    private static void Git(string directory, params string[] args) => WorktreeLab.Git(directory, args);

    private static string GitOut(string directory, params string[] args) => WorktreeLab.GitOut(directory, args);

    private async Task<string> Commit(string file, string text)
    {
        var path = Path.Combine(Repo, file);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);   // why: every path here is a file inside the repo, so it has a directory
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        Git(Repo, "add", ".");
        Git(Repo, "commit", "--quiet", "-m", file + " " + text);
        return GitOut(Repo, "rev-parse", "HEAD");
    }

    private async Task<string> Init()
    {
        _ = Directory.CreateDirectory(Repo);
        Git(Repo, "init", "--quiet");
        var base0 = await Commit("src/Judge/judge.cs", "v1");
        Git(Repo, "branch", "-M", "main");
        return base0;
    }

    private Task<string?> Warning() =>
        new BinaryStaleCheck(new SystemCommandRunner(), _binaries, _build, _world.Values, _world.Paths with { Toolkit = Repo }).Warning(CancellationToken.None).AsTask();

    [Fact, Trait("Lane", "integration")]
    public async Task A_build_from_a_branch_ahead_of_origin_main_with_its_own_input_change_reads_current()
    {
        var main = await Init();
        Git(Repo, "update-ref", "refs/remotes/origin/main", main);
        Git(Repo, "checkout", "--quiet", "-b", "fix");
        var built = await Commit("src/Judge/judge.cs", "v2-branch");
        _ = _binaries.With("judge", built, "src/Judge");

        var line = await Warning();

        Assert.DoesNotContain("judge", line ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_branch_build_missing_a_later_main_change_to_its_inputs_reads_stale()
    {
        var base0 = await Init();
        Git(Repo, "checkout", "--quiet", "-b", "fix");
        var built = await Commit("src/Other/other.cs", "branch");
        Git(Repo, "checkout", "--quiet", "main");
        var main = await Commit("src/Judge/judge.cs", "v2-main");
        Git(Repo, "update-ref", "refs/remotes/origin/main", main);
        Assert.NotEqual(base0, main, StringComparer.Ordinal);
        _ = _binaries.With("judge", built, "src/Judge");

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains($"stale: judge (built at {built})", line, StringComparison.Ordinal);
    }

    public void Dispose() => _directory.Dispose();
}
