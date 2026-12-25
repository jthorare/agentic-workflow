using System.Diagnostics;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>
/// A person's own hooks in a sandboxed session (#6182): none is removed, because one may be a guard. A hook whose program the
/// sandbox doesn't have ends quietly, where it used to print an error on every tool call, and the launch names the program once.
/// </summary>
public sealed class PersonalHooksTests
{
    private static string Settings(string eventName, params string[] commands) => new JsonObject
    {
        ["hooks"] = new JsonObject
        {
            [eventName] = new JsonArray(new JsonObject { ["hooks"] = new JsonArray([.. commands.Select(c => (JsonNode?)new JsonObject { ["type"] = "command", ["command"] = c })]) }),
        },
    }.ToJsonString();

    private static string CommandAfterFiltering(string command, string eventName = "PostToolUse")
    {
        var filtered = DroppedHooks.WithoutDroppedHooks(Settings(eventName, command));
        Assert.NotNull(filtered);
        return JsonNode.Parse(filtered)!["hooks"]![eventName]![0]!["hooks"]![0]!["command"]!.GetValue<string>();
    }

    private static async Task<(int Exit, string Output)> RunAsync(string command)
    {
        using var shell = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", command]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
        var error = shell.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var output = await shell.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await shell.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (shell.ExitCode, output + await error);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_personal_hook_without_its_program_ends_quietly()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "needs /bin/sh");

        var (exit, output) = await RunAsync(CommandAfterFiltering("aw-no-such-program hook attention"));

        Assert.Equal(0, exit);
        Assert.Empty(output);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("2")]
    [InlineData("127")]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_personal_hook_that_is_there_keeps_its_own_exit_code(string code)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "needs /bin/sh");
        var guard = Path.Combine(Path.GetTempPath(), "aw-guard-" + RealTime.NewGuid().ToString("N") + ".sh");
        await File.WriteAllTextAsync(guard, $"#!/bin/sh\nexit {code}\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(guard, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            var command = CommandAfterFiltering(guard, "PreToolUse");

            Assert.StartsWith("command -v ", command, StringComparison.Ordinal);
            Assert.Equal(int.Parse(code, System.Globalization.CultureInfo.InvariantCulture), (await RunAsync(command)).Exit);
        }
        finally
        {
            File.Delete(guard);
        }
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("PreToolUse", "/home/o/.claude/hooks/block-destructive.sh")]
    [InlineData("PreToolUse", "/home/o/.claude/hooks/hook-run.sh aw:context-guard /home/o/.claude/hooks/context-guard.sh")]
    [InlineData("PreToolUse", "p=$PPID; kill -WINCH \"$p\"")]
    [InlineData("PreToolUse", "'/home/o/my hooks/guard.sh'")]
    [InlineData("PreToolUse", "guard && log")]
    [InlineData("PreToolUse", "guard | log")]
    [InlineData("PreToolUse", "guard; log")]
    [InlineData("PreToolUse", "A=b guard")]
    [InlineData("PreToolUse", "guard\nlog")]
    [InlineData("PreToolUse", "exit 2")]
    [InlineData("PreToolUse", "export A=b")]
    [InlineData("PreToolUse", "set -e")]
    [InlineData("PreToolUse", "kill 1")]
    [InlineData("PreToolUse", "wait")]
    [InlineData("WorktreeCreate", "clove hook worktree-create")]
    public void A_command_we_must_not_rewrite_stays_as_written(string eventName, string command) =>
        Assert.Equal(command, CommandAfterFiltering(command, eventName));

    [Fact, Trait("Lane", "unit")]
    public void Filtering_twice_changes_nothing_more()
    {
        var once = DroppedHooks.WithoutDroppedHooks(Settings("PostToolUse", "clove hook attention"))!;

        Assert.Same(once, DroppedHooks.WithoutDroppedHooks(once));
    }

    // why: the note goes into the stored plan, so it takes one program word from a hook entry and nothing else from the file
    [Fact, Trait("Lane", "unit")]
    public void The_launch_note_reads_hook_entries_only_and_one_word()
    {
        var settings = JsonNode.Parse(Settings("PostToolUse", "command -v tool --token=abc >/dev/null 2>&1 || exit 0; tool"))!;
        settings["env"] = new JsonObject { ["NOTE"] = "command -v elsewhere >/dev/null 2>&1 || exit 0; elsewhere" };

        Assert.Empty(PersonalHooks.Notes(settings.ToJsonString(), [], "/usr/bin", "/home/o", static _ => null));
    }

    // why: with 'args' there is no shell to run the check, and 'onFailure' can make a missing program block: rewriting either would switch a guard off
    [Theory, Trait("Lane", "unit")]
    [InlineData("args", """["--strict"]""")]
    [InlineData("onFailure", "\"block\"")]
    [InlineData("shell", "\"powershell\"")]
    public void An_entry_that_says_how_it_runs_stays_as_written(string key, string value)
    {
        var settings = JsonNode.Parse(Settings("PreToolUse", "guard"))!;
        settings["hooks"]!["PreToolUse"]![0]!["hooks"]![0]![key] = JsonNode.Parse(value);
        var written = settings.ToJsonString();

        Assert.Same(written, DroppedHooks.WithoutDroppedHooks(written));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_launch_names_each_missing_program_once_and_no_command_line()
    {
        // The home is an empty tmpfs with one folder bound back into it, as in a real plan.
        IReadOnlyList<PlanMount> mounts = [new("/home/o", PlanMountKind.Tmpfs), new("/home/o/.local/bin", PlanMountKind.ReadOnly)];
        var copy = DroppedHooks.WithoutDroppedHooks(Settings("PostToolUse", "clove hook attention", "clove hook other", "here --flag", "/home/o/.nvm/bin/gone --secret=abc", "linked"))!;
        static string? OnHost(string path) => path switch
        {
            "/home/o/.nvm/bin/clove" or "/home/o/.local/bin/here" or "/home/o/.nvm/bin/gone" => path,
            "/home/o/.local/bin/linked" => "/home/o/.nvm/lib/linked.js",   // a link whose target the plan hides
            _ => null,
        };

        var notes = PersonalHooks.Notes(copy, mounts, "/home/o/.nvm/bin:/home/o/.local/bin:/usr/bin", "/home/o", OnHost);

        Assert.Equal(["clove", "gone", "linked"], notes.Select(n => n.Split('\'')[2]), StringComparer.Ordinal);
        Assert.DoesNotContain(notes, n => n.Contains("secret", StringComparison.Ordinal) || n.Contains("attention", StringComparison.Ordinal) || n.Contains("/home", StringComparison.Ordinal));
    }
}
