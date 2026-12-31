using System.Globalization;
using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Hooks.Host;
using Aw.Hooks.Host.Commands;
using Aw.Hooks.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests;

public sealed partial class HookLifecycleGuardsTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact, Trait("Lane", "integration")]
    public async Task CommandTable_enforces_full_size_cap_and_skips_watchdog_marker_when_full()
    {
        var work = CreateTempDir();
        try
        {
            await using var provider = BuildProvider(work, extraEnv: n => n == "AW_HOOK_COST_MAX_BYTES" ? "80" : null);
            const string payload = """{"hook_event_name":"PreToolUse","session_id":"s-cap","tool_name":"Bash","tool_input":{"command":"ls"}}""";

            Assert.Equal(0, await RunCliAsync(provider, ["pre-tool-use", "--provider", "claude"], payload));
            var costFile = Path.Combine(work, "hook-costs", "s-cap.jsonl");
            Assert.True(File.Exists(costFile + ".full"));
            _ = Assert.Single(await File.ReadAllLinesAsync(costFile, TestContext.Current.CancellationToken));

            Assert.Equal(0, await RunCliAsync(provider, ["pre-tool-use", "--provider", "claude"], payload));
            _ = Assert.Single(await File.ReadAllLinesAsync(costFile, TestContext.Current.CancellationToken));

            provider.GetRequiredService<IFailOpenLogWriter>()
                .Write(new FailOpenRecord("done-gate", FailOpenCauses.Timeout, ProviderKind.Claude, "s-cap:999:1"));
            Assert.False(File.Exists(Path.Combine(work, "hook-costs", "wd", "s-cap:999:1")));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task CommandTable_session_start_sweeps_aged_files_keeping_fresh_and_symlinks()
    {
        var work = CreateTempDir();
        try
        {
            var costsDir = Path.Combine(work, "hook-costs");
            var wdDir = Path.Combine(costsDir, "wd");
            _ = Directory.CreateDirectory(wdDir);
            var agedUtc = _now.AddDays(-20).UtcDateTime;
            var freshUtc = _now.AddDays(-2).UtcDateTime;

            var oldJsonl = SeedFile(Path.Combine(costsDir, "old.jsonl"), agedUtc);
            var oldFull = SeedFile(Path.Combine(costsDir, "old.jsonl.full"), agedUtc);
            var oldWd = SeedFile(Path.Combine(wdDir, "old:1:1"), agedUtc);
            var freshJsonl = SeedFile(Path.Combine(costsDir, "fresh.jsonl"), freshUtc);
            var target = SeedFile(Path.Combine(work, "outside-target.txt"), agedUtc);
            var linkJsonl = Path.Combine(costsDir, "link.jsonl");
            _ = File.CreateSymbolicLink(linkJsonl, target);
            _ = SeedFile(
                Path.Combine(costsDir, string.Create(CultureInfo.InvariantCulture, $".swept.{_now.ToUnixTimeSeconds() / 86_400}")),
                _now.UtcDateTime);

            await using var provider = BuildProvider(work);
            const string payload = """{"hook_event_name":"SessionStart","session_id":"s-sweep"}""";
            Assert.Equal(0, await RunCliAsync(provider, ["session-start", "--provider", "claude"], payload));

            Assert.False(File.Exists(oldJsonl));
            Assert.False(File.Exists(oldFull));
            Assert.False(File.Exists(oldWd));
            Assert.True(File.Exists(freshJsonl));
            Assert.True(File.Exists(target));
            Assert.NotNull(new FileInfo(linkJsonl).LinkTarget);
            Assert.True(File.Exists(Path.Combine(costsDir, "s-sweep.jsonl")));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task CommandTable_enforces_sandbox_flag_env_and_exclude_csv_through_FailOpenPolicy()
    {
        var work = CreateTempDir();
        try
        {
            const string payload = """{"hook_event_name":"PreToolUse","session_id":"s-sbx","tool_name":"Bash","tool_input":{"command":"ls"}}""";
            var flagExecuted = new List<string>();
            await using (var flagProvider = BuildProvider(work, registerHandlers: s => RegisterRecordingHandlers(s, flagExecuted)))
            {
                Assert.Equal(0, await RunCliAsync(
                    flagProvider,
                    ["pre-tool-use", "--provider", "claude", "--sandbox", "--exclude", "custom-guard"],
                    payload));
                Assert.Equal(["kept-guard"], flagExecuted);
            }

            var envExecuted = new List<string>();
            await using var envProvider = BuildProvider(
                work,
                extraEnv: n => n == "AW_SANDBOX" ? "1" : null,
                registerHandlers: s => RegisterRecordingHandlers(s, envExecuted));
            Assert.Equal(0, await RunCliAsync(envProvider, ["pre-tool-use", "--provider", "claude"], payload));
            Assert.Equal(["custom-guard", "kept-guard"], envExecuted);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Codecs_handle_deep_and_malformed_UpdatedInputJson_without_throwing()
    {
        var engine = new HookJsonEngine();
        var failOpen = new NullFailOpenWriter();
        IHookProtocolCodec[] codecs = [new ClaudeCodec(engine, failOpen), new CodexCodec(engine, failOpen)];
        var deepJson = BuildNestedObject(70);

        foreach (var codec in codecs)
        {
            var env = codec.Decode(
                """{"hook_event_name":"PreToolUse","session_id":"s-1","tool_name":"Bash","tool_input":{"command":"ls"}}""",
                new HookExecutionOptions { Provider = codec.Provider });

            var deepOut = codec.Encode(env, new HookDecision { Verdict = HookVerdict.Allow, UpdatedInputJson = deepJson }, "h");
            Assert.Equal(0, deepOut.ExitCode);
            Assert.Contains("\"updatedInput\"", deepOut.Stdout, StringComparison.Ordinal);

            var badAllowOut = codec.Encode(
                env,
                new HookDecision { Verdict = HookVerdict.Allow, UpdatedInputJson = "{bad" },
                "h");
            Assert.Equal(0, badAllowOut.ExitCode);
            Assert.Equal(string.Empty, badAllowOut.Stdout);

            var badOut = codec.Encode(
                env,
                new HookDecision { Verdict = HookVerdict.Ask, AdditionalContext = "kept", UpdatedInputJson = "{bad" },
                "h");
            Assert.Equal(0, badOut.ExitCode);
            using var doc = JsonDocument.Parse(badOut.Stdout);
            var h = doc.RootElement.GetProperty("hookSpecificOutput");
            Assert.Equal("ask", h.GetProperty("permissionDecision").GetString());
            Assert.Equal("kept", h.GetProperty("additionalContext").GetString());
            Assert.False(h.TryGetProperty("updatedInput", out _));
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void FailOpenLogWriter_does_not_reclaim_live_locked_file_past_stale_age()
    {
        var work = CreateTempDir();
        try
        {
            var logsDir = Path.Combine(work, "logs");
            _ = Directory.CreateDirectory(logsDir);
            var logPath = Path.Combine(logsDir, "failopen.log");
            var lockPath = logPath + ".rotating.lock";
            File.WriteAllText(logPath, new string('x', 200) + "\n");

            using var held = new FileStream(lockPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            var futureClock = new FakeTimeProvider(new DateTimeOffset(File.GetLastWriteTimeUtc(lockPath), TimeSpan.Zero).AddMinutes(5));
            var settings = new HooksSettings(n => n switch { "AW_STATE_DIR" => work, "AW_FAILOPEN_MAX_BYTES" => "100", _ => null });

            new FailOpenLogWriter(settings, futureClock).Write(new FailOpenRecord("h-live", FailOpenCauses.Timeout, ProviderKind.Claude));

            Assert.False(File.Exists(logPath + ".1"));
            Assert.True(File.Exists(lockPath));
            Assert.Contains("\"hook\":\"h-live\"", File.ReadAllText(logPath), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task ProcessRunner_post_exit_drain_respects_timeout_when_grandchild_holds_pipe_open()
    {
        var runner = new ProcessRunner();
        var req = new ProcessRunRequest
        {
            FileName = "bash",
            Arguments = ["-c", "echo done; echo err >&2; sleep 10 &"],
            Timeout = TimeSpan.FromMilliseconds(300),
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var res = await runner.RunAsync(req, TestContext.Current.CancellationToken);
        sw.Stop();
        Assert.Equal(0, res.ExitCode);
        Assert.False(res.TimedOut);
        Assert.Equal("done\n", res.Stdout);
        Assert.Equal("err\n", res.Stderr);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), "Post-exit drain hung.");

        var infSw = System.Diagnostics.Stopwatch.StartNew();
        var infRes = await runner.RunAsync(
            new ProcessRunRequest { FileName = "bash", Arguments = ["-c", "echo inf; sleep 10 &"], Timeout = Timeout.InfiniteTimeSpan },
            TestContext.Current.CancellationToken);
        infSw.Stop();
        Assert.Equal(0, infRes.ExitCode);
        Assert.Equal("inf\n", infRes.Stdout);
        Assert.True(infSw.Elapsed < TimeSpan.FromSeconds(5), "InfiniteTimeout bypassed 2s post-exit drain cap.");
    }

    private static void RegisterRecordingHandlers(IServiceCollection services, List<string> executed)
    {
        foreach (var name in new[] { "scope-gate", "send-gate", "custom-guard", "kept-guard" })
        {
            _ = services.AddSingleton<IHookHandler>(new RecordingHandler(name, executed));
        }
    }

    private static string BuildNestedObject(int depth)
    {
        var open = string.Concat(Enumerable.Repeat("{\"a\":", depth));
        var close = new string('}', depth);
        return open + "1" + close;
    }

    private static string SeedFile(string path, DateTime mtimeUtc)
    {
        File.WriteAllText(path, "{}\n");
        File.SetLastWriteTimeUtc(path, mtimeUtc);
        return path;
    }

    private static async Task<int> RunCliAsync(IServiceProvider provider, string[] args, string stdin)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        return await CommandTable.RunAsync(args, provider, new StringReader(stdin), stdout, stderr);
    }

    private static ServiceProvider BuildProvider(
        string stateDir,
        Func<string, string?>? extraEnv = null,
        Action<IServiceCollection>? registerHandlers = null)
    {
        var services = Composition.Compose(
            new ServiceCollection(),
            name => name switch
            {
                "AW_STATE_DIR" => stateDir,
                "AW_LOG_LEVEL" => "none",
                _ => extraEnv?.Invoke(name),
            },
            new FakeTimeProvider(_now));
        registerHandlers?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"aw-hooks-life-{Path.GetRandomFileName()}");
        _ = Directory.CreateDirectory(dir);
        return dir;
    }

    private sealed class RecordingHandler(string name, List<string> executed) : IHookHandler
    {
        public string Name => name;
        public HookStage Stage => HookStage.Advisory;
        public bool Handles(HookEnvelope envelope) => true;

        public Task<HookDecision> ExecuteAsync(HookEnvelope envelope, HookExecutionOptions options, CancellationToken cancellationToken)
        {
            executed.Add(name);
            return Task.FromResult(HookDecision.NeutralAllow());
        }
    }

    private sealed class NullFailOpenWriter : IFailOpenLogWriter
    {
        public void Write(FailOpenRecord record)
        {
        }
    }
}
