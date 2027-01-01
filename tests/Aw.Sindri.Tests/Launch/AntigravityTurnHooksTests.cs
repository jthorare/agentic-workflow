using System.Diagnostics;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// Regression tests for AntigravityTurnHooks: Antigravity fires PreInvocation before every LLM call inside a turn,
/// so PreInvocation must touch .prompted only when a prior turn ended (.turn-ended or .turn-failed exists).
/// Otherwise the final LLM call after writing result.json pushes .prompted past result.json's mtime and strands
/// SkillNodeWatching in Working.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class AntigravityTurnHooksTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "aw-agy-hooks-" + RealTime.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task PreInvocation_touches_prompted_only_when_starting_a_turn_after_stop_or_failure()
    {
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.Combine(_home, LaunchFiles.Directory));
        var (stopCmd, preInvCmd) = ReadCommands();
        var launch = "LCH-00000000000000000000000000000001";
        var prompted = Path.Combine(_home, LaunchFiles.Directory, launch + LaunchFiles.PromptedSuffix);
        var ended = Path.Combine(_home, LaunchFiles.Directory, launch + LaunchFiles.TurnEndedSuffix);
        var failed = Path.Combine(_home, LaunchFiles.Directory, launch + LaunchFiles.TurnFailedSuffix);

        // Turn 1: no prior turn-ended marker -> PreInvocation does not create .prompted.
        Assert.Equal("{}", await RunHook(preInvCmd, launch, ct));
        Assert.False(File.Exists(prompted));

        // Turn 1 ends -> Stop touches .turn-ended.
        Assert.Equal("{}", await RunHook(stopCmd, launch, ct));
        Assert.True(File.Exists(ended));

        // Turn 2 starts -> PreInvocation sees .turn-ended, touches .prompted, and clears .turn-ended.
        Assert.Equal("{}", await RunHook(preInvCmd, launch, ct));
        Assert.True(File.Exists(prompted));
        Assert.False(File.Exists(ended));
        var promptTime = new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);
        File.SetLastWriteTimeUtc(prompted, promptTime.UtcDateTime);

        // Mid-Turn 2 (subsequent LLM call after writing result.json): .turn-ended is absent -> .prompted mtime stays put.
        Assert.Equal("{}", await RunHook(preInvCmd, launch, ct));
        Assert.Equal(promptTime.UtcDateTime, File.GetLastWriteTimeUtc(prompted));

        // After .turn-failed -> next PreInvocation advances .prompted and clears .turn-failed.
        await File.WriteAllTextAsync(failed, string.Empty, ct);
        Assert.Equal("{}", await RunHook(preInvCmd, launch, ct));
        Assert.False(File.Exists(failed));
        Assert.True(File.GetLastWriteTimeUtc(prompted) > promptTime.UtcDateTime);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Stop_skips_turn_ended_when_antigravity_is_waiting_on_background_subagents()
    {
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.Combine(_home, LaunchFiles.Directory));
        var (stopCmd, _) = ReadCommands();
        var launch = "LCH-00000000000000000000000000000002";
        var ended = Path.Combine(_home, LaunchFiles.Directory, launch + LaunchFiles.TurnEndedSuffix);
        var tool = Path.Combine(_home, LaunchFiles.Directory, launch + LaunchFiles.ToolRunningSuffix);

        // Explicit fullyIdle:false on NO_TOOL_CALL -> background subagents still running -> do NOT touch .turn-ended.
        await File.WriteAllTextAsync(tool, string.Empty, ct);
        Assert.Equal("{}", await RunHook(stopCmd, launch, ct, """{"terminationReason":"NO_TOOL_CALL","fullyIdle":false}"""));
        Assert.False(File.Exists(ended));
        Assert.False(File.Exists(tool));

        // Omitted fullyIdle (protojson default for false) on NO_TOOL_CALL -> do NOT touch .turn-ended.
        Assert.Equal("{}", await RunHook(stopCmd, launch, ct, """{"terminationReason":"NO_TOOL_CALL","executionNum":1}"""));
        Assert.False(File.Exists(ended));

        // fullyIdle:true on NO_TOOL_CALL -> genuinely idle -> touch .turn-ended.
        Assert.Equal("{}", await RunHook(stopCmd, launch, ct, """{"terminationReason":"NO_TOOL_CALL","fullyIdle":true}"""));
        Assert.True(File.Exists(ended));

        // ERROR termination with fullyIdle:false -> still touches .turn-ended so failures are never hidden.
        File.Delete(ended);
        Assert.Equal("{}", await RunHook(stopCmd, launch, ct, """{"terminationReason":"ERROR","fullyIdle":false}"""));
        Assert.True(File.Exists(ended));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task SessionStart_touches_started_and_on_resume_also_marks_turn_ended()
    {
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.Combine(_home, LaunchFiles.Directory));

        var openLaunch = "LCH-00000000000000000000000000000003";
        using (var openDoc = JsonDocument.Parse(AntigravityTurnHooks.Render()))
        {
            var startCmd = openDoc.RootElement.GetProperty("aw:sindri-turn-hooks").GetProperty("SessionStart")[0].GetProperty("command").GetString()!;
            Assert.Equal("{}", await RunHook(startCmd, openLaunch, ct));
        }

        Assert.True(File.Exists(Path.Combine(_home, LaunchFiles.Directory, openLaunch + LaunchFiles.StartedSuffix)));
        Assert.False(File.Exists(Path.Combine(_home, LaunchFiles.Directory, openLaunch + LaunchFiles.TurnEndedSuffix)));

        var resumeLaunch = "LCH-00000000000000000000000000000004";
        using (var resumeDoc = JsonDocument.Parse(AntigravityTurnHooks.Render(resume: true)))
        {
            foreach (var handler in resumeDoc.RootElement.GetProperty("aw:sindri-turn-hooks").GetProperty("SessionStart").EnumerateArray())
            {
                Assert.Equal("{}", await RunHook(handler.GetProperty("command").GetString()!, resumeLaunch, ct));
            }
        }

        Assert.True(File.Exists(Path.Combine(_home, LaunchFiles.Directory, resumeLaunch + LaunchFiles.StartedSuffix)));
        Assert.True(File.Exists(Path.Combine(_home, LaunchFiles.Directory, resumeLaunch + LaunchFiles.TurnEndedSuffix)));
    }

    private static (string Stop, string PreInvocation) ReadCommands()
    {
        using var doc = JsonDocument.Parse(AntigravityTurnHooks.Render());
        var hooks = doc.RootElement.GetProperty("aw:sindri-turn-hooks");
        var stop = hooks.GetProperty("Stop")[0].GetProperty("command").GetString()!;
        var preInv = hooks.GetProperty("PreInvocation")[0].GetProperty("command").GetString()!;
        return (stop, preInv);
    }

    private async Task<string> RunHook(string command, string launch, CancellationToken ct, string? stdin = null)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("/bin/sh")
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            },
        };
        process.StartInfo.ArgumentList.Add("-c");
        process.StartInfo.ArgumentList.Add(command);
        process.StartInfo.Environment["AW_SINDRI_HOME"] = _home;
        process.StartInfo.Environment["AW_SINDRI_LAUNCH"] = launch;
        _ = process.Start();
        if (stdin is not null)
        {
            await process.StandardInput.WriteAsync(stdin.AsMemory(), ct);
        }

        process.StandardInput.Close();
        var stdout = await process.StandardOutput.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        Assert.Equal(0, process.ExitCode);
        return stdout.Trim();
    }
}
