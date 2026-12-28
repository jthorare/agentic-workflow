using System.Diagnostics;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>Who works in a worktree on macOS (issue 6956): one lsof look at every working folder, and a look that fails keeps the tree.</summary>
public sealed class MacWorktreeHoldersTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-held").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    private static string Real(string path) => RealPath.Of(path)!;

    private static string Process101(string folder) => $"p101\ncnode\nfcwd\nn{folder}\n";

    private static ValueTask<string?> Look(string? lsof, string path) => new GitWorktreeInspector(new MacWorktreeHolders(new Lsof(lsof), ownUid: 501)).HeldBy(path, Token);

    [Fact, Trait("Lane", "integration")]
    public async Task A_process_in_the_tree_or_below_it_holds_it()
    {
        var tree = Folder("feat");

        Assert.Equal("process 101 (node)", await Look(Process101(Real(tree)), tree));
        Assert.Equal("process 101 (node)", await Look(Process101(Real(tree) + "/src/app"), tree + "/"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_folder_whose_name_starts_the_same_is_another_folder()
    {
        var tree = Folder("feat");

        Assert.Null(await Look(Process101(Real(Folder("feat-2"))), tree));
        Assert.Null(await Look(Process101(Real(_root)), tree));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_reached_through_a_link_is_compared_by_its_real_folder()
    {
        var tree = Folder("feat");
        var link = Path.Combine(_root, "link");
        _ = Directory.CreateSymbolicLink(link, tree);

        Assert.Equal("process 101 (node)", await Look(Process101(Real(tree)), link));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_escapes_lsof_writes_are_read_back_and_letter_case_does_not_matter()
    {
        var tree = Folder("caf\u00e9 a\\b");
        var written = Real(_root) + "/CAF\\xc3\\xa9 a\\\\b";

        Assert.Equal("process 101 (node)", await Look(Process101(written), tree));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("p101\ncnode\nfcwd\n")]
    public async Task A_look_that_shows_no_working_folder_cannot_tell(string? lsof) =>
        Assert.Equal(WorktreeHolders.Unknown, await Look(lsof, Folder("feat")));

    [Fact, Trait("Lane", "integration")]
    public async Task A_remove_keeps_the_tree_when_the_look_fails_and_says_so()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/held")).Value;
        rig.RemovalLook = new GitWorktreeInspector(new MacWorktreeHolders(new Lsof(null), ownUid: 501));

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeInUse.Code, removed.Error.Code);
        Assert.Contains(WorktreeHolders.Unknown, removed.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("end it first", removed.Error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(tree.Path));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_real_look_finds_a_process_this_test_started_in_the_folder()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "lsof's look is the macOS one");
        var tree = Folder("feat");
        var other = Folder("feat-2");
        var info = new ProcessStartInfo("/bin/sleep") { UseShellExecute = false, WorkingDirectory = tree };
        info.ArgumentList.Add("120");
        using var child = Process.Start(info) ?? throw new InvalidOperationException("sleep did not start");
        try
        {
            var inspector = new GitWorktreeInspector();

            Assert.True(inspector.SeesHolders);
            Assert.Equal($"process {child.Id} (sleep)", await inspector.HeldBy(tree, Token));
            Assert.Null(await inspector.HeldBy(other, Token));
        }
        finally
        {
            child.Kill();
            await child.WaitForExitAsync(Token);
        }
    }

    // lsof answering one recorded look; null is a missing, hung or failed lsof
    private sealed class Lsof(string? output) : IMacTools
    {
        public string? Run(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
            tool == MacProcessTable.Lsof && arguments.Contains("cwd", StringComparer.Ordinal) ? output : null;
    }
}
