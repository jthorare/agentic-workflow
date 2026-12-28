using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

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

    private static GitWorktreeInspector Inspector(params string?[] looks) => new(new MacWorktreeHolders(new Lsof(looks), ownUid: 501));

    private static ValueTask<string?> Look(string? lsof, string path) => Inspector(lsof).HeldBy(path, Token);

    [Fact, Trait("Lane", "integration")]
    public async Task A_process_in_the_tree_or_below_it_holds_it()
    {
        var tree = Folder("feat");
        var below = Folder("feat/src/app");

        Assert.Equal("process 101 (node)", await Look(Process101(Real(tree)), tree));
        Assert.Equal("process 101 (node)", await Look(Process101(Real(below)), tree + "/"));
        Assert.Equal("process 101 (node)", await Look(Process101(Real(tree) + "/deleted"), tree));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_folder_whose_name_starts_the_same_is_another_folder()
    {
        var tree = Folder("feat");

        Assert.Null(await Look(Process101(Real(Folder("feat-2"))), tree));
        Assert.Null(await Look(Process101(Real(_root)), tree));
        Assert.Null(await Look(Process101(Real(_root)), Path.Combine(_root, "gone")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_reached_through_a_link_is_the_same_folder()
    {
        var tree = Folder("feat");
        var link = Path.Combine(_root, "link");
        _ = Directory.CreateSymbolicLink(link, tree);

        Assert.Equal("process 101 (node)", await Look(Process101(Real(tree)), link));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_escapes_lsof_writes_are_read_back()
    {
        var tree = Folder("caf\u00e9 a\\b");

        Assert.Equal("process 101 (node)", await Look(Process101(Real(_root) + "/caf\\xc3\\xa9 a\\\\b"), tree));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Another_spelling_of_the_folder_is_the_same_folder_on_macOS()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "the macOS volume takes either letter case and either form of an accent");
        _ = Folder("cafe\u0301");   // decomposed on disk

        Assert.Equal("process 101 (node)", await Look(Process101(Real(_root) + "/cafe\\xcc\\x81"), Path.Combine(_root, "caf\u00e9")));
        Assert.Equal("process 101 (node)", await Look(Process101(Real(_root) + "/cafe\\xcc\\x81"), Path.Combine(_root, "CAF\u00c9")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_long_path_of_a_folder_is_the_same_folder_on_macOS()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "/System/Volumes/Data is macOS's");
        var real = Real(Folder("feat"));

        Assert.Equal("process 101 (node)", await Look(Process101(real), "/System/Volumes/Data" + real));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("p102\ncx\nfcwd\n")]                     // no folder line
    [InlineData("p102\ncx\nfcwd\nn(unknown)\n")]         // a folder that is no path
    [InlineData("p102\ncx\nfcwd\nn/x/a^Ab\n")]           // a control character, which '^A' alone does not tell from those two letters
    [InlineData("p102\ncx\nfcwd\nn/x/a^[b\n")]
    [InlineData("p102\ncx\nfcwd\nn/x/a\\qb\n")]           // an escape lsof does not write
    [InlineData("p102\ncx\nfcwd\nn/x/a\\xffb\n")]         // bytes that are no UTF-8
    public async Task One_unreadable_process_beside_a_readable_one_cannot_be_ruled_out(string unreadable)
    {
        var tree = Folder("feat");
        var elsewhere = Process101(Real(_root));

        var named = WorktreeHolders.Unknown + " (it can't read the folder of process 102 (x))";

        Assert.Equal(named, await Look(elsewhere + unreadable, tree));
        Assert.Equal(named, await Look(unreadable + elsewhere, tree));
        Assert.Equal("process 101 (node)", await Look(unreadable + Process101(Real(tree)), tree));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_that_is_no_folder_any_more_has_nobody_in_it()
    {
        var file = Path.Combine(_root, "file");
        await File.WriteAllTextAsync(file, "x", Token);

        Assert.Null(await Look(Process101(Real(_root)), file + "/tree"));   // ENOTDIR
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_that_cannot_be_looked_at_is_not_a_tree_with_nobody_in_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess, "a folder's mode stops the look only for an ordinary Unix user");
        var closed = Folder("closed");
        var tree = Folder("closed/feat");
        var look = Process101(Real(_root));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(closed, UnixFileMode.None);
        }

        try
        {
            Assert.Equal(WorktreeHolders.Unknown, await Look(look, tree));
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(closed, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void An_agent_whose_folder_cannot_be_compared_keeps_the_tree()
    {
        var tree = Real(Folder("feat"));
        var elsewhere = Real(Folder("other"));
        var sessions = new InMemorySessionSnapshot();
        var session = new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("s-1")), 1, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch) { Cwd = elsewhere };
        sessions.Publish(new SessionSnapshot([session], [], [], KnownInstants.Epoch));

        var reason = new WorktreeAgents(sessions, new CannotCompare(new FileRepoScanTree(_root)), new FakeTimeProvider(KnownInstants.Epoch)).In(tree);

        Assert.Contains("can't compare", reason, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public void A_partial_answer_of_the_tool_is_no_answer_when_the_whole_one_is_needed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a shell script");
        string[] partial = ["-c", "echo p1; exit 1"];

        Assert.Equal("p1\n", new MacToolRunner(MacToolRunner.CallBudget).Run("/bin/sh", partial, Token));
        Assert.Null(new MacToolRunner(MacToolRunner.CallBudget, takePartial: false).Run("/bin/sh", partial, Token));
    }

    [Fact, Trait("Lane", "integration")]
    public void An_agent_in_the_long_path_of_a_tree_is_found()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "/System/Volumes/Data is macOS's");
        var tree = Real(Folder("feat"));
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var sessions = new InMemorySessionSnapshot();
        var session = new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("s-1")), 1, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch) { Cwd = "/System/Volumes/Data" + tree };
        sessions.Publish(new SessionSnapshot([session], [], [], KnownInstants.Epoch));

        var reason = new WorktreeAgents(sessions, new FileRepoScanTree(_root), clock).In(tree);

        Assert.Contains("still works in", reason, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_remove_looks_once_more_right_before_git_removes_the_tree()
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/late")).Value;
        rig.RemovalLook = Inspector(Process101(Real(_root)), Process101(Real(tree.Path)));

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeInUse.Code, removed.Error.Code);
        Assert.True(Directory.Exists(tree.Path));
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
        rig.RemovalLook = Inspector([null]);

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

    // the real tree on a system whose C library has no 'stat' to compare two folders with
    private sealed class CannotCompare(IRepoScanTree inner) : IRepoScanTree
    {
        public string Home => inner.Home;

        public string? Real(string path) => inner.Real(path);

        public bool? Same(string first, string second) => null;

        public IReadOnlyList<string> Folders(string folder) => inner.Folders(folder);

        public GitMarker Marker(string folder) => inner.Marker(folder);

        public ValueTask<string?> Origin(string checkout, CancellationToken cancellationToken) => inner.Origin(checkout, cancellationToken);

        public int Worktrees(string checkout) => inner.Worktrees(checkout);
    }

    // lsof answering the recorded looks in turn, the last one from then on; null is a missing, hung or failed lsof
    private sealed class Lsof(string?[] looks) : IMacTools
    {
        private int _next;

        public string? Run(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
            tool == MacProcessTable.Lsof && arguments.Contains("cwd", StringComparer.Ordinal) ? looks[Math.Min(_next++, looks.Length - 1)] : null;
    }
}
