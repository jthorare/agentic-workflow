using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Tests.Scripts;

/// <summary>
/// The remove command with stubs first on PATH that act like the BSD tools on macOS: 'readlink' refuses '-f' (before macOS 12.3), and 'stat' takes
/// '-f '%Lp'' and '-f '%u:%g'' and refuses the GNU '-c'. This proves the fallback path keeps the mode and the symlink. macOS itself: not run.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BsdToolsRemoveScriptTests
{
    private static readonly string _command = AuthorizedKeysCommands.Remove(RemoveScriptTests.Mine).Value;

    public static TheoryData<string> Shells => ScriptWorld.StubShells;

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_symlinked_file_keeps_its_link_and_mode_without_readlink_f_and_stat_c(string shell)
    {
        using var world = BsdWorld(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        var target = Path.Combine(world.Root, "dotfiles-ak");
        await File.WriteAllTextAsync(target, $"{RemoveScriptTests.A}\n{RemoveScriptTests.Mine}\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        _ = File.CreateSymbolicLink(world.AuthorizedKeys, "../../dotfiles-ak");

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "removed"), (run.ExitCode, run.Stdout));
        Assert.Equal("../../dotfiles-ak", new FileInfo(world.AuthorizedKeys).LinkTarget);
        Assert.Equal($"{RemoveScriptTests.A}\n", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(target));
    }

    [Theory]
    [InlineData("sh", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead)]
    [InlineData("dash", UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData("bash", UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    public async Task A_plain_file_keeps_its_mode_without_readlink_f_and_stat_c(string shell, UnixFileMode mode)
    {
        using var world = BsdWorld(shell);
        RemoveScriptTests.Write(world, $"{RemoveScriptTests.A}\n{RemoveScriptTests.Mine}\n");
        File.SetUnixFileMode(world.AuthorizedKeys, mode);

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "removed"), (run.ExitCode, run.Stdout));
        Assert.Equal(mode, File.GetUnixFileMode(world.AuthorizedKeys));
    }

    private static ScriptWorld BsdWorld(string shell)
    {
        var world = ScriptWorld.For(shell);
        var stat = ScriptWorld.Find("stat");
        var readlink = ScriptWorld.Find("readlink");
        Assert.SkipWhen(stat is null || readlink is null, "no stat or readlink to build the stubs on");
        _ = world.Stub("readlink", $"[ \"$1\" = -f ] && {{ echo 'readlink: illegal option -- f' >&2; exit 1; }}\nexec {readlink} \"$@\"\n");
        _ = world.Stub(
            "stat",
            "[ \"$1\" = -c ] && { echo 'stat: illegal option -- c' >&2; exit 1; }\n[ \"$1\" = -f ] || exit 1\n" +
            $"case \"$2\" in %Lp) {stat} -c %a \"$3\" 2>/dev/null || exec {stat} -f %Lp \"$3\";; %u:%g) {stat} -c %u:%g \"$3\" 2>/dev/null || exec {stat} -f %u:%g \"$3\";; *) exit 1;; esac\n");   // the real stat is GNU on Linux and BSD on macOS
        return world;
    }
}
