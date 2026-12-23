using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Tests.Scripts;

/// <summary>
/// Runs the real find-sindri snippet (through <see cref="SindriCommands.Status"/>) and both start forms (<see cref="SindriCommands.Start"/>) under sh, dash, bash --posix, zsh and busybox sh.
/// The stub sindri writes its arguments and its session id to a file. 'uname' and 'launchctl' are stubs, so the macOS form runs on any OS.
/// macOS itself: not run.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class SindriScriptTests
{
    private const string Echoing = "echo \"$0 $*\"\n";

    public static TheoryData<string> Shells => ScriptWorld.Shells;

    public static TheoryData<string, string> StubShellsAndHomes => ScriptWorld.StubShellsAndHomes;

    public static TheoryData<string, string> ShellsAndHomes => ScriptWorld.ShellsAndHomes;

    [Theory]
    [MemberData(nameof(ShellsAndHomes))]
    public async Task Sindri_on_the_path_is_used(string shell, string home)
    {
        using var world = ScriptWorld.For(shell, home);
        var path = world.Stub("sindri", Echoing);

        var run = await world.Run(shell, SindriCommands.Status);

        Assert.Equal((0, $"{path} remote status --json"), (run.ExitCode, run.Stdout));
    }

    [Theory]
    [MemberData(nameof(ShellsAndHomes))]
    public async Task Sindri_only_in_the_local_bin_folder_is_found_even_when_home_has_a_space_or_a_quote(string shell, string home)
    {
        using var world = ScriptWorld.For(shell, home);
        var path = Install(world, ".local/bin");

        var run = await world.Run(shell, SindriCommands.Status);

        Assert.Equal((0, $"{path} remote status --json"), (run.ExitCode, run.Stdout));
    }

    [Theory]
    [MemberData(nameof(ShellsAndHomes))]
    public async Task Sindri_only_in_the_toolkit_folder_is_found(string shell, string home)
    {
        using var world = ScriptWorld.For(shell, home);
        var path = Install(world, ".agentic-workflow/bin/cs/current");

        var run = await world.Run(shell, SindriCommands.Status);

        Assert.Equal((0, $"{path} remote status --json"), (run.ExitCode, run.Stdout));
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task Sindri_on_the_path_wins_over_the_local_bin_folder(string shell)
    {
        using var world = ScriptWorld.For(shell);
        var onPath = world.Stub("sindri", Echoing);
        _ = Install(world, ".local/bin");

        var run = await world.Run(shell, SindriCommands.Status);

        Assert.Equal($"{onPath} remote status --json", run.Stdout);
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task A_folder_or_a_plain_file_with_the_name_is_passed_over(string shell)
    {
        using var world = ScriptWorld.For(shell);
        _ = Directory.CreateDirectory(Path.Combine(world.Home, ".local/bin/sindri"));
        var path = Install(world, ".agentic-workflow/bin/cs/current");
        var found = await world.Run(shell, SindriCommands.Status);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        Assert.Equal((0, $"{path} remote status --json"), (found.ExitCode, found.Stdout));
        Assert.Equal(127, (await world.Run(shell, SindriCommands.Status)).ExitCode);
    }

    [Theory]
    [MemberData(nameof(Shells))]
    public async Task No_sindri_anywhere_exits_127_for_status_pair_and_start(string shell)
    {
        using var world = ScriptWorld.For(shell);

        foreach (var command in new[] { SindriCommands.Status, SindriCommands.Pair, SindriCommands.Start })
        {
            Assert.Equal(127, (await world.Run(shell, command)).ExitCode);
        }
    }

    [Theory]
    [MemberData(nameof(ShellsAndHomes))]
    public async Task The_linux_start_runs_sindri_headless_in_a_new_session_and_returns_at_once(string shell, string home)
    {
        using var world = ScriptWorld.For(shell, home);
        Assert.SkipWhen(ScriptWorld.Find("setsid") is null, "no setsid on this box");
        var started = Prepare(world, mac: false, setsid: true);

        var run = await world.Run(shell, SindriCommands.Start, new Dictionary<string, string>(StringComparer.Ordinal) { ["OUT"] = started });

        AssertStarted(world, run, started, expectNewSession: true);
    }

    [Theory]
    [MemberData(nameof(StubShellsAndHomes))]
    public async Task The_linux_start_works_with_nohup_alone_when_there_is_no_setsid(string shell, string home)
    {
        using var world = ScriptWorld.For(shell, home);
        var started = Prepare(world, mac: false, setsid: false);

        var run = await world.Run(shell, SindriCommands.Start, new Dictionary<string, string>(StringComparer.Ordinal) { ["OUT"] = started });

        AssertStarted(world, run, started, expectNewSession: false);
    }

    [Theory]
    [MemberData(nameof(StubShellsAndHomes))]
    public async Task The_mac_start_passes_the_path_as_an_argument_so_a_quote_or_a_space_arrives_intact(string shell, string home)
    {
        using var world = ScriptWorld.For(shell, home);
        var started = Prepare(world, mac: true, setsid: false);

        var run = await world.Run(shell, SindriCommands.Start, new Dictionary<string, string>(StringComparer.Ordinal) { ["OUT"] = started });

        AssertStarted(world, run, started, expectNewSession: false);
        var launchctl = await File.ReadAllLinesAsync(Path.Combine(world.Root, "launchctl.log"), TestContext.Current.CancellationToken);
        Assert.Equal("asuser", launchctl[0]);
        Assert.True(int.TryParse(launchctl[1], out _), "launchctl asuser takes the user id");
    }

    private static string Install(ScriptWorld world, string folder)
    {
        var dir = Path.Combine(world.Home, folder);
        _ = Directory.CreateDirectory(dir);
        return ExecutableScript.Write(Path.Combine(dir, "sindri"), Echoing);
    }

    // The stub sindri records its path, its arguments, its pid and its session id, then stays alive so the test can see the shell did not wait for it.
    private static string Prepare(ScriptWorld world, bool mac, bool setsid)
    {
        string[] tools = ["id", "sleep", "ps", "nohup", "dirname", "cat", "mv"];
        world.Isolate(setsid ? [.. tools, "setsid"] : tools);
        var started = Path.Combine(world.Root, "started");
        _ = world.Stub("uname", $"echo {(mac ? "Darwin" : "Linux")}\n");
        if (mac)
        {
            _ = world.Stub("launchctl", $"printf '%s\\n' \"$@\" > '{Path.Combine(world.Root, "launchctl.log")}'\nshift; shift\nexec \"$@\"\n");
        }

        var dir = Path.Combine(world.Home, ".local/bin");
        _ = Directory.CreateDirectory(dir);
        _ = ExecutableScript.Write(
            Path.Combine(dir, "sindri"),
            "{ echo \"$0\"; echo \"$*\"; echo \"$$\"; ps -o sid= -p $$; } > \"$OUT.tmp\"\nmv \"$OUT.tmp\" \"$OUT\" 2>/dev/null || cat \"$OUT.tmp\" > \"$OUT\"\nexec sleep 30\n");
        return started;
    }

    private static void AssertStarted(ScriptWorld world, ScriptRun run, string started, bool expectNewSession)
    {
        Assert.Equal(0, run.ExitCode);
        var lines = ScriptWorld.WaitForLines(started, 4);
        var pid = int.Parse(lines[2], System.Globalization.CultureInfo.InvariantCulture);
        world.Track(pid);
        Assert.Equal(Path.Combine(world.Home, ".local/bin/sindri"), lines[0]);
        Assert.Equal("--headless", lines[1]);
        Assert.True(ScriptWorld.Alive(pid), "the shell returned while sindri still runs");
        if (expectNewSession)
        {
            Assert.Equal(lines[2], lines[3].Trim());
        }
    }
}
