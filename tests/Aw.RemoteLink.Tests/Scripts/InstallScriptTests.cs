using System.Text;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;

namespace Aw.RemoteLink.Tests.Scripts;

/// <summary>
/// Runs the real add command (<see cref="AuthorizedKeysCommands.Install"/>) under sh, dash, bash --posix, zsh and busybox sh, each test in its own temp HOME.
/// The command string carries its values; nothing is read from stdin, so stdin is closed. macOS itself: not run.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class InstallScriptTests
{
    private static readonly string _line = AuthorizedKeyLine.Render(new FakeKeySigner("phone"), "laptop").Value;
    private static readonly string _command = AuthorizedKeysCommands.Install(_line).Value;
    private static readonly byte[] _other = Encoding.ASCII.GetBytes("ssh-rsa AAAAB3other joi@desk\n");

    public static TheoryData<string> Shells => ScriptWorld.Shells;

    public static TheoryData<string, string> ShellsAndHomes => ScriptWorld.ShellsAndHomes;

    [Theory]
    [MemberData(nameof(ShellsAndHomes))]
    public async Task With_no_ssh_folder_it_makes_the_folder_0700_and_the_file_0600_with_the_line(string shell, string home)
    {
        using var world = ScriptWorld.For(shell, home);

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "added"), (run.ExitCode, run.Stdout));
        Assert.Equal(_line + "\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(world.Ssh));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(world.AuthorizedKeys));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task An_empty_file_gets_the_line_alone(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        await File.WriteAllBytesAsync(world.AuthorizedKeys, [], TestContext.Current.CancellationToken);

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "added"), (run.ExitCode, run.Stdout));
        Assert.Equal(_line + "\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_last_line_without_a_newline_gets_one_before_the_new_line(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        await File.WriteAllTextAsync(world.AuthorizedKeys, "ssh-rsa AAAAB3other joi@desk", TestContext.Current.CancellationToken);

        _ = await world.Run(shell, _command);

        Assert.Equal("ssh-rsa AAAAB3other joi@desk\n" + _line + "\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_key_that_is_already_there_changes_nothing_byte_for_byte(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        var same = _other.Concat(Encoding.ASCII.GetBytes(_line.Replace(" sindri-phone:laptop", " by-hand@phone", StringComparison.Ordinal) + "\r\n")).ToArray();
        await File.WriteAllBytesAsync(world.AuthorizedKeys, same, TestContext.Current.CancellationToken);

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "present"), (run.ExitCode, run.Stdout));
        Assert.Equal(same, await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_key_that_is_only_in_a_comment_line_is_added_because_sshd_skips_comments(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        await File.WriteAllTextAsync(world.AuthorizedKeys, " # " + _line + "\n", TestContext.Current.CancellationToken);

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "added"), (run.ExitCode, run.Stdout));
        Assert.Equal(" # " + _line + "\n" + _line + "\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_file_that_is_a_symlink_stays_one_and_its_target_gets_the_line_and_keeps_its_mode(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        var target = Path.Combine(world.Root, "dotfiles-authorized_keys");
        await File.WriteAllBytesAsync(target, _other, TestContext.Current.CancellationToken);
        File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        _ = File.CreateSymbolicLink(world.AuthorizedKeys, target);

        _ = await world.Run(shell, _command);

        Assert.Equal(target, new FileInfo(world.AuthorizedKeys).LinkTarget);
        Assert.Equal(Encoding.ASCII.GetString(_other) + _line + "\n", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead, File.GetUnixFileMode(target));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_ssh_folder_that_is_a_symlink_stays_one_and_its_target_gets_the_file(string shell)
    {
        using var world = ScriptWorld.For(shell);
        var real = Path.Combine(world.Root, "dotfiles-ssh");
        _ = Directory.CreateDirectory(real);
        _ = Directory.CreateSymbolicLink(world.Ssh, real);

        var run = await world.Run(shell, _command);

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(real, new DirectoryInfo(world.Ssh).LinkTarget);
        Assert.Equal(_line + "\n", await File.ReadAllTextAsync(Path.Combine(real, "authorized_keys"), TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_key_that_is_there_is_found_in_a_file_with_a_byte_that_is_no_text(string shell)
    {
        using var world = ScriptWorld.For(shell);
        byte[] bytes = [.. Encoding.ASCII.GetBytes("ssh-rsa AAAAB3c jos"), 0xE9, .. Encoding.ASCII.GetBytes($"@caf\n{_line}\n")];
        _ = Directory.CreateDirectory(world.Ssh);
        await File.WriteAllBytesAsync(world.AuthorizedKeys, bytes, TestContext.Current.CancellationToken);

        var run = await world.Run(shell, _command, new Dictionary<string, string>(StringComparer.Ordinal) { ["LC_ALL"] = "C.UTF-8" });

        Assert.Equal((0, "present"), (run.ExitCode, run.Stdout));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    // Nothing could tell whether the last line ends in a newline, so an append could join two keys into one broken line.
    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_file_that_cannot_be_read_gets_no_line(string shell)
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "root ignores file permissions");
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        await File.WriteAllTextAsync(world.AuthorizedKeys, "ssh-rsa AAAAB3a a@h", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(world.AuthorizedKeys, UnixFileMode.UserWrite);

        var run = await world.Run(shell, _command);

        File.SetUnixFileMode(world.AuthorizedKeys, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("ssh-rsa AAAAB3a a@h", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_link_to_a_file_that_is_not_there_gets_no_new_file(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        var target = Path.Combine(world.Root, "keys");
        _ = File.CreateSymbolicLink(world.AuthorizedKeys, target);

        var run = await world.Run(shell, _command);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("isn't there", run.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(target));
    }
}
