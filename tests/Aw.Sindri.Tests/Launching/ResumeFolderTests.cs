using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launching;

/// <summary>A resume starts in the folder where the conversation began, read from what the open recorded (#6425).</summary>
[Lane(TestLane.Unit)]
public sealed class ResumeFolderTests
{
    private static readonly LaunchId _open = LaunchId.From("LCH-" + new string('0', 31) + "1");
    private static readonly LaunchId _resume = LaunchId.From("LCH-" + new string('0', 31) + "2");

    private readonly LauncherRig _rig = new();

    [Theory]
    [InlineData("/work/demo/.claude/worktrees/sindri-open-x", "/work/demo/.claude/worktrees/sindri-open-x")]
    [InlineData("/work/demo", null)]   // opened in the checkout
    [InlineData(null, null)]   // opened before the folder was recorded, without a sandbox: the checkout
    public async Task A_resume_asks_for_the_folder_the_open_recorded(string? recorded, string? expected)
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
        using var caller = _rig.Caller();
        _rig.Launcher.PreChosenSession = SessionId.From("0198f2a1-0000-7000-8000-000000000001");
        _rig.Launcher.OpenedFolder = recorded;
        await _rig.Request(_open);
        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick())));
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(_open, SessionEndReason.Exit, 0), "session.ended:" + _open.Value, A.FirstItemId);

        await _rig.Request(_resume, LaunchMode.Resume);
        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), p => p.Request.Launch == _resume)));

        Assert.Equal(expected, _rig.Launcher.Requests[^1].Worktree);
    }

    [Theory]
    [InlineData("/r/kept", false, "/r/kept")]
    [InlineData(null, true, "/r/repo/.claude/worktrees/sindri-open-LCH-00000000000000000000000000000001")]
    [InlineData(null, false, "/r/repo/")]
    public void A_launch_from_before_the_record_had_its_worktree_only_with_a_sandbox(string? recorded, bool sandboxed, string expected) =>
        Assert.Equal(expected, LaunchFolders.Of("/r/repo/", _open, recorded, sandboxed));
}
