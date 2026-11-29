using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Ports;
using Aw.Meta.Features.MergeRun;
using Aw.Meta.Infrastructure.Files;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Worktrees;

/// <summary>#4515: macOS Finder's .DS_Store writes and open handles are not the lane using a tree whose pull request merged.</summary>
public sealed class FinderMetadataTests : IDisposable
{
    private const string Lane = "/work/.claude/worktrees/lane";
    private const string FinderCommand = "/System/Library/CoreServices/Finder.app/Contents/MacOS/Finder";
    private static readonly DateTime _t0 = new(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _t1 = _t0.AddHours(2);

    private readonly List<string> _directories = [];
    private readonly MetaWorld _world = new();

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private async Task<string> Tree()
    {
        var root = Directory.CreateTempSubdirectory("aw-meta-finder-").FullName;
        _directories.Add(root);
        var sub = Path.Combine(root, "src");
        _ = Directory.CreateDirectory(sub);
        await File.WriteAllTextAsync(Path.Combine(root, "a.txt"), "a", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(sub, "b.txt"), "b", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(Path.Combine(root, "a.txt"), _t0);
        File.SetLastWriteTimeUtc(Path.Combine(sub, "b.txt"), _t0);
        File.SetLastWriteTimeUtc(sub, _t0);
        File.SetLastWriteTimeUtc(root, _t0);
        return root;
    }

    private static Task<Result<DateTimeOffset>> Newest(string root) =>
        new DirectoryWorktreeFiles(_ => null).NewestChange(root, [], CancellationToken.None).AsTask();

    [Fact, Trait("Lane", "unit")]
    public async Task Finder_writing_a_ds_store_file_and_bumping_its_folder_does_not_move_the_newest_change()
    {
        var root = await Tree();
        var sub = Path.Combine(root, "src");
        await File.WriteAllTextAsync(Path.Combine(root, ".DS_Store"), "x", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(sub, ".DS_Store"), "x", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(Path.Combine(root, ".DS_Store"), _t1);
        File.SetLastWriteTimeUtc(Path.Combine(sub, ".DS_Store"), _t1);
        File.SetLastWriteTimeUtc(sub, _t1);
        File.SetLastWriteTimeUtc(root, _t1);

        var result = await Newest(root);

        Assert.True(result.IsSuccess);
        Assert.Equal(new DateTimeOffset(_t0, TimeSpan.Zero), result.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_real_file_edited_later_still_gives_its_time()
    {
        var root = await Tree();
        File.SetLastWriteTimeUtc(Path.Combine(root, "src", "b.txt"), _t1);

        var result = await Newest(root);

        Assert.True(result.IsSuccess);
        Assert.Equal(new DateTimeOffset(_t1, TimeSpan.Zero), result.Value);
    }

    private sealed class MergedRun : IService<MergeRunRequest, MergeRunResponse>
    {
        public ValueTask<Result<MergeRunResponse>> Handle(MergeRunRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(new MergeRunResponse(request.Pr, Merged: true, [], "sha", "announce")));
    }

    private async Task<string> SweepWith(string command)
    {
        var merged = A.At(90).ToString("O", CultureInfo.InvariantCulture);
        _ = _world.Runner
            .When("git fetch", string.Empty)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Lane + "\nHEAD bbbbbbb\nbranch refs/heads/feat\n")
            .When("gh pr list", "[{\"number\":7,\"state\":\"MERGED\",\"headRefName\":\"feat\",\"headRefOid\":\"bbbbbbb\",\"mergedAt\":\"" + merged + "\"}]")
            .When("--not origin/main", "0\n")
            .When("--not --remotes", "0\n")
            .When("status --porcelain", string.Empty)
            .When("rev-parse --show-toplevel", request => new CommandResult(0, request.Cwd + "\n", string.Empty, TimedOut: false))
            .When("worktree remove", string.Empty)
            .When("worktree prune", string.Empty);
        _world.WorktreeFiles.Touch(Lane, A.At(60));
        _world.Locations.Add(new ProcessLocation(862, command, [Lane + "/.DS_Store"]));
        await _world.Ready();
        var result = await new SweepAfterMergeService(new MergedRun(), _world.Config, _world.Sweeper).Handle(new MergeRunRequest(7), CancellationToken.None);
        Assert.True(result.IsSuccess);
        return result.Value.Worktrees ?? string.Empty;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Finder_holding_a_file_in_a_merged_tree_is_not_an_occupant()
    {
        var line = await SweepWith(FinderCommand);

        Assert.DoesNotContain("in use by", line, StringComparison.Ordinal);
        Assert.Contains("removed 1", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Any_other_process_in_a_merged_tree_is_still_an_occupant()
    {
        var line = await SweepWith("node server.js");

        Assert.Contains("in use by pid 862", line, StringComparison.Ordinal);
    }
}
