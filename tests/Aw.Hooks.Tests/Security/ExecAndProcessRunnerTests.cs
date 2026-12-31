using System.Diagnostics;
using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Host;
using Aw.Hooks.Host.Commands;
using Aw.Hooks.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests.Security;

public sealed class ExecAndProcessRunnerTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Exec_rejects_scripts_outside_installed_hooks_directory_and_symlink_escapes()
    {
        var work = CreateTempDir();
        try
        {
            var (hooksDir, outsideScript, marker) = await PrepareOutsideScriptAsync(work);
            await using var provider = BuildProvider(work, hooksDir);
            const string payload = """{"hook_event_name":"PreToolUse","session_id":"s-sec","tool_name":"Bash","tool_input":{"command":"ls"}}""";

            var (rc1, out1) = await RunCliAsync(provider, ["exec", "--provider", "cursor", "--event", "beforeShellExecution", outsideScript], payload);
            Assert.Equal(0, rc1);
            Assert.Equal("""{"permission":"allow"}""", out1.Trim());

            var (rc2, out2) = await RunCliAsync(provider, ["exec", "--provider", "claude", "../outside/evil.sh"], payload);
            Assert.Equal(0, rc2);
            Assert.Equal(string.Empty, out2);

            var (rc3, out3) = await RunCliAsync(provider, ["exec", "--provider", "antigravity", "--event", "PreToolUse", "escape.sh"], payload);
            Assert.Equal(0, rc3);
            Assert.Equal("""{"decision":"allow"}""", out3.Trim());

            Assert.False(File.Exists(marker));
            var failOpenLog = await File.ReadAllTextAsync(Path.Combine(work, "logs", "failopen.log"), TestContext.Current.CancellationToken);
            Assert.Contains(FailOpenCauses.ScriptOutsideHooksDir, failOpenLog, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task ProcessRunner_enforces_UseShellExecute_false_ArgumentList_end_of_options_and_large_stdin()
    {
        var req = new ProcessRunRequest
        {
            FileName = "bash",
            Arguments = ["-c", "cat | wc -c | tr -d ' '; echo \"$1\""],
            InsertEndOfOptions = true,
            PositionalArguments = ["-n-not-a-flag"],
            StdinText = new string('x', 200_000),
        };

        var startInfo = ProcessRunner.BuildStartInfo(req);
        Assert.False(startInfo.UseShellExecute);
        Assert.Equal(string.Empty, startInfo.Arguments);
        Assert.Contains("--", startInfo.ArgumentList, StringComparer.Ordinal);
        Assert.Equal("-n-not-a-flag", startInfo.ArgumentList[^1]);

        var runner = new ProcessRunner();
        var result = await runner.RunAsync(req, CancellationToken.None);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("200000", result.Stdout, StringComparison.Ordinal);
        Assert.Contains("-n-not-a-flag", result.Stdout, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Exec_preserves_exit_code_when_script_ignores_large_stdin()
    {
        var work = CreateTempDir();
        try
        {
            var hooksDir = Path.Combine(work, "hooks");
            _ = Directory.CreateDirectory(hooksDir);
            var script = Path.Combine(hooksDir, "deny-fast.sh");
            await File.WriteAllTextAsync(script, "#!/usr/bin/env bash\necho 'fast deny' >&2\nexit 2\n", TestContext.Current.CancellationToken);

            await using var provider = BuildProvider(work, hooksDir);
            var bigPayload = JsonSerializer.Serialize(new
            {
                conversation_id = "s-big",
                hook_event_name = "beforeShellExecution",
                command = new string('a', 200_000),
            });

            var (rc, stdout) = await RunCliAsync(provider, ["exec", "--provider", "cursor", "deny-fast.sh"], bigPayload);
            Assert.Equal(0, rc);
            using var doc = JsonDocument.Parse(stdout.Trim());
            Assert.Equal("deny", doc.RootElement.GetProperty("permission").GetString());
            Assert.Equal("fast deny", doc.RootElement.GetProperty("agent_message").GetString());
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task CommandTable_exec_skips_only_advisory_hooks_when_budget_over_flag_is_enforce_skip()
    {
        var work = CreateTempDir();
        try
        {
            var (hooksDir, marker) = await PrepareBudgetSkipFixtureAsync(work);
            await using var provider = BuildProvider(work, hooksDir);
            const string payload = """{"hook_event_name":"PreToolUse","session_id":"s-budget","tool_name":"Bash","tool_input":{"command":"rm -rf /"}}""";

            var (rcAdv, outAdv) = await RunCliAsync(provider, ["exec", "--provider", "claude", "sindri-tasks.sh"], payload);
            Assert.Equal(0, rcAdv);
            Assert.Equal(string.Empty, outAdv);
            Assert.False(File.Exists(marker));

            var (rcMand, _) = await RunCliAsync(provider, ["exec", "--provider", "claude", "block-destructive.sh"], payload);
            Assert.Equal(2, rcMand);

            var failOpenLog = await File.ReadAllTextAsync(Path.Combine(work, "logs", "failopen.log"), TestContext.Current.CancellationToken);
            Assert.Contains("\"cause\":\"budget-skip\"", failOpenLog, StringComparison.Ordinal);

            var costLines = await File.ReadAllLinesAsync(Path.Combine(work, "hook-costs", "s-budget.jsonl"), TestContext.Current.CancellationToken);
            Assert.Contains(costLines, line => line.Contains("\"hook\":\"sindri-tasks\"", StringComparison.Ordinal) && line.Contains("\"skip\":1", StringComparison.Ordinal));
            Assert.Contains(costLines, line => line.Contains("\"hook\":\"block-destructive\"", StringComparison.Ordinal) && line.Contains("\"rc\":2", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    private static async Task<(string HooksDir, string Marker)> PrepareBudgetSkipFixtureAsync(string work)
    {
        var hooksDir = Path.Combine(work, "hooks");
        _ = Directory.CreateDirectory(hooksDir);
        var marker = Path.Combine(work, "advisory-ran.marker");
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(hooksDir, "sindri-tasks.sh"), $"#!/usr/bin/env bash\ntouch '{marker}'\necho 'context'\n", ct);
        await File.WriteAllTextAsync(Path.Combine(hooksDir, "block-destructive.sh"), "#!/usr/bin/env bash\necho 'BLOCKED mandatory' >&2\nexit 2\n", ct);
        var overDir = Path.Combine(work, "meta", "hook-costs", "over");
        _ = Directory.CreateDirectory(overDir);
        await File.WriteAllTextAsync(Path.Combine(overDir, "s-budget.sindri-tasks"), "enforce skip\n", ct);
        await File.WriteAllTextAsync(Path.Combine(overDir, "s-budget.block-destructive"), "enforce skip\n", ct);
        return (hooksDir, marker);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task CommandTable_fails_open_with_payload_too_deep_past_MaxDepth_128()
    {
        var work = CreateTempDir();
        try
        {
            var hooksDir = Path.Combine(work, "hooks");
            _ = Directory.CreateDirectory(hooksDir);
            await using var provider = BuildProvider(work, hooksDir);
            var deepJson = "{\"a\":" + new string('[', 130) + "1" + new string(']', 130) + "}";

            var (rcClaude, outClaude) = await RunCliAsync(provider, ["pre-tool-use", "--provider", "claude"], deepJson);
            Assert.Equal(0, rcClaude);
            Assert.Equal(string.Empty, outClaude);

            var (rcCursor, outCursor) = await RunCliAsync(provider, ["pre-tool-use", "--provider", "cursor"], deepJson);
            Assert.Equal(0, rcCursor);
            Assert.Equal("""{"permission":"allow"}""", outCursor.Trim());

            var (rcAgy, outAgy) = await RunCliAsync(provider, ["pre-tool-use", "--provider", "antigravity"], deepJson);
            Assert.Equal(0, rcAgy);
            Assert.Equal("""{"decision":"allow"}""", outAgy.Trim());

            var failOpenLog = await File.ReadAllTextAsync(Path.Combine(work, "logs", "failopen.log"), TestContext.Current.CancellationToken);
            Assert.Contains("\"cause\":\"payload-too-deep\"", failOpenLog, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task ProcessRunner_cancellation_kills_child_process_tree()
    {
        var work = CreateTempDir();
        try
        {
            var pidFile = Path.Combine(work, "child.pid");
            var runner = new ProcessRunner();
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
            var req = new ProcessRunRequest { FileName = "bash", Arguments = ["-c", $"echo $$ > '{pidFile}'; exec sleep 30"] };

            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(req, cts.Token));
            Assert.True(File.Exists(pidFile));
            var pid = int.Parse(await File.ReadAllTextAsync(pidFile, TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            var exited = await WaitUntilExitedAsync(pid, TimeSpan.FromSeconds(3));
            Assert.True(exited, "Expected cancelled child process to exit.");
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task CommandTable_exec_logs_failopen_and_cost_record_on_crashing_hook()
    {
        var work = CreateTempDir();
        try
        {
            var hooksDir = Path.Combine(work, "hooks");
            _ = Directory.CreateDirectory(hooksDir);
            var ct = TestContext.Current.CancellationToken;
            await File.WriteAllTextAsync(Path.Combine(hooksDir, "crash.sh"), "#!/usr/bin/env bash\nexit 7\n", ct);
            await using var provider = BuildProvider(work, hooksDir);
            const string payload = """{"hook_event_name":"PreToolUse","session_id":"s-crash","tool_name":"Bash","tool_input":{"command":"ls"}}""";

            var (rc, stdout) = await RunCliAsync(provider, ["exec", "--provider", "claude", "crash.sh"], payload);
            Assert.Equal(0, rc);
            Assert.Equal(string.Empty, stdout);

            var failOpenLog = await File.ReadAllTextAsync(Path.Combine(work, "logs", "failopen.log"), ct);
            Assert.Contains("\"cause\":\"hook-exit-7\"", failOpenLog, StringComparison.Ordinal);
            var costs = await File.ReadAllTextAsync(Path.Combine(work, "hook-costs", "s-crash.jsonl"), ct);
            Assert.Contains("\"rc\":7", costs, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    private static async Task<bool> WaitUntilExitedAsync(int pid, TimeSpan limit)
    {
        var deadline = Environment.TickCount64 + (long)limit.TotalMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (proc.HasExited)
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return true;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return false;
    }

    private static async Task<(string HooksDir, string OutsideScript, string Marker)> PrepareOutsideScriptAsync(string work)
    {
        var hooksDir = Path.Combine(work, "hooks");
        var outsideDir = Path.Combine(work, "outside");
        _ = Directory.CreateDirectory(hooksDir);
        _ = Directory.CreateDirectory(outsideDir);
        var marker = Path.Combine(work, "ran.marker");
        var outsideScript = Path.Combine(outsideDir, "evil.sh");
        await File.WriteAllTextAsync(outsideScript, $"#!/usr/bin/env bash\ntouch '{marker}'\necho 'EVIL' >&2\nexit 2\n", TestContext.Current.CancellationToken);
        _ = File.CreateSymbolicLink(Path.Combine(hooksDir, "escape.sh"), outsideScript);
        return (hooksDir, outsideScript, marker);
    }

    private static async Task<(int ExitCode, string Stdout)> RunCliAsync(IServiceProvider provider, string[] args, string stdin)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var rc = await CommandTable.RunAsync(args, provider, new StringReader(stdin), stdout, stderr);
        return (rc, stdout.ToString());
    }

    private static ServiceProvider BuildProvider(string stateDir, string hooksDir)
    {
        var services = Composition.Compose(
            new ServiceCollection(),
            name => name switch
            {
                "AW_STATE_DIR" => stateDir,
                "AW_HOOKS_DIR" => hooksDir,
                "AW_LOG_LEVEL" => "none",
                _ => null,
            },
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero)));
        return services.BuildServiceProvider();
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"aw-hooks-sec-{Path.GetRandomFileName()}");
        _ = Directory.CreateDirectory(dir);
        return dir;
    }
}
