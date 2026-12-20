using System.Text;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;

namespace Aw.RemoteLink.Tests.Scripts;

/// <summary>
/// Runs the real remove command (<see cref="AuthorizedKeysCommands.Remove"/>) under sh, dash, bash --posix, zsh and busybox sh, each test in its own temp HOME.
/// macOS itself: not run; <see cref="BsdToolsRemoveScriptTests"/> stubs the BSD tools. A disk that fills is simulated with stubs that fail first on PATH.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class RemoveScriptTests
{
    internal const string Mine = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIMinePhn sindri-phone:laptop";
    internal const string Desk = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIDeskPhn sindri-phone:desk";
    internal const string A = "ssh-rsa AAAAB3a a@h";
    internal const string B = "no-pty ssh-rsa AAAAB3b b@h";

    private static readonly string _command = AuthorizedKeysCommands.Remove(Mine).Value;

    public static TheoryData<string> Shells => ScriptWorld.Shells;

    public static TheoryData<string> StubShells => ScriptWorld.StubShells;

    public static TheoryData<string, string> ShellsAndHomes => ScriptWorld.ShellsAndHomes;

    public static TheoryData<string, string> ShellsAndPositions
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var shell in Shells.Select(static row => row.Data))
            {
                foreach (var position in new[] { "first", "middle", "last", "only" })
                {
                    data.Add(shell, position);
                }
            }

            return data;
        }
    }

    public static TheoryData<string, string, byte> ShellsAndOddBytes
    {
        get
        {
            var data = new TheoryData<string, string, byte>();
            foreach (var shell in Shells.Select(static row => row.Data))
            {
                foreach (var locale in new[] { "C.UTF-8", "en_US.UTF-8", "C" })
                {
                    data.Add(shell, locale, 0xE9);
                    data.Add(shell, locale, 0);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ShellsAndPositions))]
    public async Task Our_line_goes_wherever_it_stands_and_every_other_byte_stays(string shell, string position)
    {
        using var world = ScriptWorld.For(shell);
        var (before, after) = position switch
        {
            "first" => ($"{Mine}\n{A}\n{B}\n", $"{A}\n{B}\n"),
            "middle" => ($"{A}\n{Mine}\n{B}\n", $"{A}\n{B}\n"),
            "last" => ($"{A}\n{B}\n{Mine}\n", $"{A}\n{B}\n"),
            _ => ($"{Mine}\n", string.Empty),
        };
        Write(world, before);

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "removed"), (run.ExitCode, run.Stdout));
        Assert.Equal(after, await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(Directory.GetFiles(world.Ssh), static f => f.Contains("sindri-phone", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_file_without_our_line_stays_byte_identical(string shell)
    {
        using var world = ScriptWorld.For(shell);
        var bytes = Encoding.ASCII.GetBytes($"{A}\r\n# note\n{Desk}\n{B}");
        Write(world, bytes);

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "none"), (run.ExitCode, run.Stdout));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_missing_file_gives_none(string shell)
    {
        using var world = ScriptWorld.For(shell);

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "none"), (run.ExitCode, run.Stdout));
        Assert.False(File.Exists(world.AuthorizedKeys));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task Another_phones_line_for_another_computer_stays(string shell)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, $"{Mine}\n{Desk}\n");

        _ = await world.Run(shell, _command);

        Assert.Equal($"{Desk}\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task Every_copy_of_our_line_goes_because_two_installs_that_overlapped_can_write_it_twice(string shell)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, $"{Mine}\n{A}\n{Mine}\n{Mine}\n{Desk}\n{Mine}");

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "removed"), (run.ExitCode, run.Stdout));
        Assert.Equal($"{A}\n{Desk}\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_comment_line_that_names_our_key_stays_because_sshd_skips_it_and_it_is_not_ours(string shell)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, $"# {Mine}\n{Mine}\n{A}\n");

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "removed"), (run.ExitCode, run.Stdout));
        Assert.Equal($"# {Mine}\n{A}\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    // Two installs that both looked before either wrote: the stub holds the grep that looks for the key until both have looked, so the line is there twice for real.
    [Theory]
    [MemberData(nameof(StubShells))]
    public async Task Two_installs_that_overlap_write_the_line_twice_and_one_remove_takes_both(string shell)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, $"{A}\n");
        var grep = ScriptWorld.Find("grep");
        var looked = Path.Combine(world.Root, "looked");
        _ = world.Stub("grep", $"case \"$1\" in -*q*) ;; *) exec {grep} \"$@\";; esac\n{grep} \"$@\"; rc=$?\necho x >> '{looked}'\ni=0; while [ \"$(wc -l < '{looked}')\" -lt 2 ] && [ $i -lt 200 ]; do sleep 0.05; i=$((i+1)); done\nexit $rc\n");
        var line = AuthorizedKeyLine.Render(new FakeKeySigner("phone"), "laptop").Value;
        var install = AuthorizedKeysCommands.Install(line).Value;

        var runs = await Task.WhenAll(world.Run(shell, install), world.Run(shell, install));
        var twice = await File.ReadAllLinesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken);
        var removed = await world.Run(shell, _command);

        Assert.All(runs, static r => Assert.Equal((0, "added"), (r.ExitCode, r.Stdout)));
        Assert.Equal([A, line, line], twice);
        Assert.Equal((0, "removed"), (removed.ExitCode, removed.Stdout));
        Assert.Equal($"{A}\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task Windows_line_ends_on_the_lines_that_stay_are_kept(string shell)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, Encoding.ASCII.GetBytes($"{A}\r\n{Mine}\r\n{B}\r\n"));

        _ = await world.Run(shell, _command);

        Assert.Equal(Encoding.ASCII.GetBytes($"{A}\r\n{B}\r\n"), await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task Removing_the_last_line_that_has_no_newline_leaves_the_others_untouched(string shell)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, $"{A}\n{B}\n{Mine}");

        _ = await world.Run(shell, _command);

        Assert.Equal($"{A}\n{B}\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_kept_last_line_without_a_newline_gains_one_which_is_the_one_known_byte_change(string shell)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, $"{Mine}\n{A}");

        _ = await world.Run(shell, _command);

        Assert.Equal($"{A}\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("sh", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead)]
    [InlineData("dash", UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData("bash", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead)]
    public async Task The_mode_of_the_file_is_kept(string shell, UnixFileMode mode)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, $"{A}\n{Mine}\n");
        File.SetUnixFileMode(world.AuthorizedKeys, mode);

        _ = await world.Run(shell, _command);

        Assert.Equal(mode, File.GetUnixFileMode(world.AuthorizedKeys));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_symlinked_file_stays_a_symlink_and_its_target_changes_in_place_with_its_mode(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        var target = Path.Combine(world.Root, "dotfiles-ak");
        await File.WriteAllTextAsync(target, $"{A}\n{Mine}\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        _ = File.CreateSymbolicLink(world.AuthorizedKeys, "../../dotfiles-ak");

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "removed"), (run.ExitCode, run.Stdout));
        Assert.Equal("../../dotfiles-ak", new FileInfo(world.AuthorizedKeys).LinkTarget);
        Assert.Equal($"{A}\n", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(target));
        Assert.Empty(Directory.GetFiles(world.Root, "*sindri-phone*", SearchOption.AllDirectories));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_folder_that_cannot_be_written_leaves_the_old_file_and_no_temp_file_and_fails(string shell)
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "root ignores file permissions");
        using var world = ScriptWorld.For(shell);
        var bytes = Encoding.ASCII.GetBytes($"{A}\n{Mine}\n");
        Write(world, bytes);
        File.SetUnixFileMode(world.Ssh, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        var run = await world.Run(shell, _command);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
        Assert.Equal(["authorized_keys"], Directory.GetFileSystemEntries(world.Ssh).Select(Path.GetFileName).ToArray());
    }

    [Theory]
    [MemberData(nameof(StubShells))]
    public async Task A_rename_that_fails_leaves_the_old_file_and_removes_the_temp_file(string shell)
    {
        using var world = ScriptWorld.For(shell);
        var bytes = Encoding.ASCII.GetBytes($"{A}\n{Mine}\n");
        Write(world, bytes);
        _ = world.Stub("mv", "echo 'mv: cannot move: No space left on device' >&2\nexit 1\n");

        var run = await world.Run(shell, _command);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
        Assert.Equal(["authorized_keys"], Directory.GetFileSystemEntries(world.Ssh).Select(Path.GetFileName).ToArray());
    }

    [Theory]
    [MemberData(nameof(StubShells))]
    public async Task A_write_that_fails_while_the_temp_file_fills_leaves_the_old_file_and_removes_the_temp_file(string shell)
    {
        using var world = ScriptWorld.For(shell);
        var grep = ScriptWorld.Find("grep");
        var bytes = Encoding.ASCII.GetBytes($"{A}\n{Mine}\n");
        Write(world, bytes);
        _ = world.Stub("grep", $"case \"$1\" in -avE) echo 'grep: write error: No space left on device' >&2; exit 2;; esac\nexec {grep} \"$@\"\n");

        var run = await world.Run(shell, _command);

        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
        Assert.Equal(["authorized_keys"], Directory.GetFileSystemEntries(world.Ssh).Select(Path.GetFileName).ToArray());
    }

    [Theory]
    [MemberData(nameof(ShellsAndHomes))]
    public async Task A_home_with_a_space_or_a_quote_works(string shell, string home)
    {
        using var world = ScriptWorld.For(shell, home);
        Write(world, $"{A}\n{Mine}\n");

        var run = await world.Run(shell, _command);

        Assert.Equal((0, "removed"), (run.ExitCode, run.Stdout));
        Assert.Equal($"{A}\n", await File.ReadAllTextAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    // GNU grep calls such a file binary under a UTF-8 locale and leaves out lines, with exit 0.
    [Theory]
    [MemberData(nameof(ShellsAndOddBytes))]
    public async Task A_byte_that_is_no_text_in_the_computers_locale_costs_no_other_line(string shell, string locale, byte odd)
    {
        using var world = ScriptWorld.For(shell);
        byte[] other = [.. Encoding.ASCII.GetBytes("ssh-rsa AAAAB3c jos"), odd, .. Encoding.ASCII.GetBytes("@caf\n")];
        byte[] kept = [.. Encoding.ASCII.GetBytes($"{A}\n"), .. other, .. Encoding.ASCII.GetBytes($"{B}\n")];
        Write(world, [.. Encoding.ASCII.GetBytes($"{A}\n"), .. other, .. Encoding.ASCII.GetBytes($"{Mine}\n{B}\n")]);

        var run = await world.Run(shell, _command, new Dictionary<string, string>(StringComparer.Ordinal) { ["LANG"] = locale, ["LC_ALL"] = locale });

        Assert.Equal((0, "removed"), (run.ExitCode, run.Stdout));
        Assert.Equal(kept, await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_file_that_cannot_be_read_fails_and_is_never_reported_as_clean(string shell)
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "root ignores file permissions");
        using var world = ScriptWorld.For(shell);
        Write(world, $"{A}\n{Mine}\n");
        File.SetUnixFileMode(world.AuthorizedKeys, UnixFileMode.UserWrite);

        var run = await world.Run(shell, _command);

        Assert.Equal((1, string.Empty), (run.ExitCode, run.Stdout));
        Assert.NotEmpty(run.Stderr);
    }

    // The stub drops one line of every answer that leaves lines out, whatever the options are called, and writes down that it did.
    [Theory]
    [MemberData(nameof(StubShells))]
    public async Task A_grep_that_leaves_out_one_line_too_many_changes_nothing(string shell)
    {
        using var world = ScriptWorld.For(shell);
        var bytes = Encoding.ASCII.GetBytes($"{A}\n{Mine}\n{B}");
        Write(world, bytes);
        var used = Path.Combine(world.Root, "used");
        _ = world.Stub("grep", $"case \"$1\" in -*v*) echo x >> '{used}'; {ScriptWorld.Find("grep")} \"$@\" | tail -n +2;; *) exec {ScriptWorld.Find("grep")} \"$@\";; esac\n");

        var run = await world.Run(shell, _command);

        Assert.True(File.Exists(used));
        await Refused(world, run, "isn't the old one", bytes);
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_key_that_another_line_holds_too_changes_nothing_and_fails(string shell)
    {
        using var world = ScriptWorld.For(shell);
        var bytes = Encoding.ASCII.GetBytes($"{Mine}\n{Mine.Replace("laptop", "other", StringComparison.Ordinal)}\n");
        Write(world, bytes);

        await Refused(world, await world.Run(shell, _command), "holds this phone's key", bytes);
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_key_that_only_another_line_holds_is_not_none(string shell)
    {
        using var world = ScriptWorld.For(shell);
        var bytes = Encoding.ASCII.GetBytes($"{Mine.Split(" sindri")[0]} pasted by hand\n");
        Write(world, bytes);

        await Refused(world, await world.Run(shell, _command), "didn't write holds its key", bytes);
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_folder_it_cannot_enter_is_a_failure_and_not_none(string shell)
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "root ignores file permissions");
        using var world = ScriptWorld.For(shell);
        Write(world, $"{Mine}\n");
        File.SetUnixFileMode(world.Ssh, UnixFileMode.None);

        var run = await world.Run(shell, _command);

        Assert.Equal((1, string.Empty), (run.ExitCode, run.Stdout));
        Assert.Contains("can't open", run.Stderr, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_link_to_a_file_that_is_not_there_is_a_failure_and_not_none(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(world.Ssh);
        _ = File.CreateSymbolicLink(world.AuthorizedKeys, Path.Combine(world.Root, "unmounted", "keys"));

        var run = await world.Run(shell, _command);

        Assert.Equal((1, string.Empty), (run.ExitCode, run.Stdout));
        Assert.Contains("isn't there", run.Stderr, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_home_without_an_ssh_folder_gives_none_and_makes_nothing(string shell)
    {
        using var world = ScriptWorld.For(shell);

        Assert.Equal((0, "none"), await world.Run(shell, _command) is var run ? (run.ExitCode, run.Stdout) : default);
        Assert.False(Directory.Exists(world.Ssh));
    }

    private static async Task Refused(ScriptWorld world, ScriptRun run, string why, byte[] bytes)
    {
        Assert.Equal((1, string.Empty), (run.ExitCode, run.Stdout));
        Assert.Contains(why, run.Stderr, StringComparison.Ordinal);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(world.AuthorizedKeys, TestContext.Current.CancellationToken));
        Assert.Equal(["authorized_keys"], Directory.GetFileSystemEntries(world.Ssh).Select(Path.GetFileName).ToArray());
    }

    [Theory]
    [MemberData(nameof(StubShells))]
    public async Task A_rename_that_claims_success_and_did_nothing_is_a_failure(string shell)
    {
        using var world = ScriptWorld.For(shell);
        Write(world, $"{A}\n{Mine}\n");
        _ = world.Stub("mv", "exit 0\n");

        var run = await world.Run(shell, _command);

        Assert.Equal((1, string.Empty), (run.ExitCode, run.Stdout));
        Assert.NotEmpty(run.Stderr);
        Assert.Equal(["authorized_keys"], Directory.GetFileSystemEntries(world.Ssh).Select(Path.GetFileName).ToArray());
    }

    internal static void Write(ScriptWorld world, string text) => Write(world, Encoding.ASCII.GetBytes(text));

    internal static void Write(ScriptWorld world, byte[] bytes)
    {
        _ = Directory.CreateDirectory(world.Ssh);
        File.WriteAllBytes(world.AuthorizedKeys, bytes);
    }
}
