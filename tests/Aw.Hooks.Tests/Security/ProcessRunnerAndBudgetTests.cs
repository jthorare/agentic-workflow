using System.Diagnostics;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Host;
using Aw.Hooks.Host.Commands;
using Aw.Hooks.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests.Security;

public sealed class ProcessRunnerAndBudgetTests
{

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
    public async Task Dispatch_skips_only_advisory_handlers_when_budget_over_flag_is_enforce_skip()
    {
        var work = CreateTempDir();
        try
        {
            var ct = TestContext.Current.CancellationToken;
            var overDir = Path.Combine(work, "meta", "hook-costs", "over");
            _ = Directory.CreateDirectory(overDir);
            await File.WriteAllTextAsync(Path.Combine(overDir, "s-budget.sindri-tasks"), "enforce skip\n", ct);
            await File.WriteAllTextAsync(Path.Combine(overDir, "s-budget.block-destructive"), "enforce skip\n", ct);
            await using var provider = BuildProvider(work);

            var (rcAdv, outAdv) = await RunCliAsync(provider, ["user-prompt-submit", "--provider", "claude", "--only", "sindri-tasks"],
                """{"hook_event_name":"UserPromptSubmit","session_id":"s-budget","prompt":"hi"}""");
            Assert.Equal(0, rcAdv);
            Assert.Equal(string.Empty, outAdv);

            var (rcMand, _) = await RunCliAsync(provider, ["pre-tool-use", "--provider", "claude", "--only", "block-destructive"],
                """{"hook_event_name":"PreToolUse","session_id":"s-budget","tool_name":"Bash","tool_input":{"command":"rm -rf /"}}""");
            Assert.Equal(2, rcMand);

            var failOpenLog = await File.ReadAllTextAsync(Path.Combine(work, "logs", "failopen.log"), ct);
            Assert.Contains("\"cause\":\"budget-skip\"", failOpenLog, StringComparison.Ordinal);

            var costLines = await File.ReadAllLinesAsync(Path.Combine(work, "hook-costs", "s-budget.jsonl"), ct);
            Assert.Contains(costLines, line => line.Contains("\"hook\":\"sindri-tasks\"", StringComparison.Ordinal) && line.Contains("\"skip\":1", StringComparison.Ordinal));
            Assert.Contains(costLines, line => line.Contains("\"hook\":\"aw-hook\"", StringComparison.Ordinal) && line.Contains("\"rc\":2", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }


    [Fact, Trait("Lane", "integration")]
    public async Task CommandTable_fails_open_with_payload_too_deep_past_MaxDepth_128()
    {
        var work = CreateTempDir();
        try
        {
            await using var provider = BuildProvider(work);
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
            using var cts = new CancellationTokenSource();
            var req = new ProcessRunRequest { FileName = "bash", Arguments = ["-c", $"echo $$ > '{pidFile}.new'; mv '{pidFile}.new' '{pidFile}'; exec sleep 30"] };

            var run = Task.Run(() => runner.RunAsync(req, cts.Token), TestContext.Current.CancellationToken);   // it can block until the process ends
            while (!File.Exists(pidFile) && !run.IsCompleted)
            {
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }

            await cts.CancelAsync();
            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
            var pid = int.Parse(await File.ReadAllTextAsync(pidFile, TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            var exited = await WaitUntilExitedAsync(pid, TimeSpan.FromSeconds(3));
            Assert.True(exited, "Expected cancelled child process to exit.");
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


    private static async Task<(int ExitCode, string Stdout)> RunCliAsync(IServiceProvider provider, string[] args, string stdin)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var rc = await CommandTable.RunAsync(args, provider, new StringReader(stdin), stdout, stderr);
        return (rc, stdout.ToString());
    }

    private static ServiceProvider BuildProvider(string stateDir)
    {
        var services = Composition.Compose(
            new ServiceCollection(),
            name => name switch
            {
                "AW_STATE_DIR" => stateDir,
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
