using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Aw.Hooks.Core.Ids;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol;
using Aw.Hooks.Infrastructure;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests;

public sealed class FailOpenAndCostsTests
{
    [Fact, Trait("Lane", "unit")]
    public void JsonEngine_enforces_MaxDepth_128_and_handles_200KiB_payloads()
    {
        var engine = new HookJsonEngine();

        var okJson = "{\"a\":" + new string('[', 120) + "1" + new string(']', 120) + "}";
        var okRes = engine.ParseObject(okJson);
        Assert.True(okRes.IsSuccess);
        okRes.Value.Dispose();

        var deepJson = "{\"a\":" + new string('[', 130) + "1" + new string(']', 130) + "}";
        Assert.False(engine.ParseObject(deepJson).IsSuccess);

        var padded = "{\"session_id\":\"s-big\",\"hook_event_name\":\"PreToolUse\",\"pad\":\"" + new string('x', 220_000) + "\"}";
        var padRes = engine.ParseObject(padded);
        Assert.True(padRes.IsSuccess);
        Assert.Equal(220_000, padRes.Value.RootElement.GetProperty("pad").GetString()?.Length);
        padRes.Value.Dispose();
    }

    [Fact, Trait("Lane", "integration")]
    public void FailOpenLogWriter_writes_0600_allowlisted_rows_and_rotates()
    {
        var work = CreateTempDir();
        try
        {
            var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
            var settings = new HooksSettings(n => n switch { "AW_STATE_DIR" => work, "AW_FAILOPEN_MAX_BYTES" => "120", _ => null });
            var writer = new FailOpenLogWriter(settings, clock);

            writer.Write(new FailOpenRecord("send-gate", "secret-token-should-not-appear", ProviderKind.Claude));
            var logPath = Path.Combine(work, "logs", "failopen.log");
            Assert.True(File.Exists(logPath));
            var firstLine = File.ReadAllText(logPath).Trim();
            Assert.DoesNotContain("secret-token", firstLine, StringComparison.Ordinal);
            using (var doc = JsonDocument.Parse(firstLine))
            {
                Assert.Equal("HOOK-FAILOPEN", doc.RootElement.GetProperty("event").GetString());
                Assert.Equal("unknown", doc.RootElement.GetProperty("cause").GetString());
                Assert.Equal("claude", doc.RootElement.GetProperty("provider").GetString());
            }

            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(logPath));
            }

            writer.Write(new FailOpenRecord("codex-adapter", FailOpenCauses.InputUnparsable, ProviderKind.Codex));
            writer.Write(new FailOpenRecord("cursor-adapter", FailOpenCauses.HookExit(7), ProviderKind.Cursor));
            Assert.True(File.Exists(logPath + ".1"));
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void FailOpenLogWriter_enforces_rotation_lock_reclaims_stale_lock_and_refuses_symlink_lock()
    {
        var work = CreateTempDir();
        try
        {
            var logsDir = Path.Combine(work, "logs");
            _ = Directory.CreateDirectory(logsDir);
            var logPath = Path.Combine(logsDir, "failopen.log");
            var lockPath = logPath + ".rotating.lock";
            var rotatedPath = logPath + ".1";
            File.WriteAllText(logPath, new string('x', 200) + "\n");

            // 1. Fresh lock (age <= 1m) skips rotation while still appending the row.
            File.WriteAllText(lockPath, string.Empty);
            var freshClock = new FakeTimeProvider(new DateTimeOffset(File.GetLastWriteTimeUtc(lockPath), TimeSpan.Zero).AddSeconds(10));
            var settings = new HooksSettings(n => n switch { "AW_STATE_DIR" => work, "AW_FAILOPEN_MAX_BYTES" => "100", _ => null });
            new FailOpenLogWriter(settings, freshClock).Write(new FailOpenRecord("h1", FailOpenCauses.Timeout, ProviderKind.Claude));
            Assert.False(File.Exists(rotatedPath));
            Assert.True(File.Exists(lockPath));

            // 2. Stale lock (age > 1m) is reclaimed and rotation succeeds.
            var staleClock = new FakeTimeProvider(new DateTimeOffset(File.GetLastWriteTimeUtc(lockPath), TimeSpan.Zero).AddMinutes(2));
            new FailOpenLogWriter(settings, staleClock).Write(new FailOpenRecord("h2", FailOpenCauses.Timeout, ProviderKind.Claude));
            Assert.True(File.Exists(rotatedPath));
            Assert.False(File.Exists(lockPath));

            // 3. Symlinked lock is never deleted and prevents rotation.
            File.Delete(rotatedPath);
            File.WriteAllText(logPath, new string('y', 200) + "\n");
            var target = Path.Combine(work, "keep-me.txt");
            File.WriteAllText(target, "keep");
            _ = File.CreateSymbolicLink(lockPath, target);
            new FailOpenLogWriter(settings, staleClock).Write(new FailOpenRecord("h3", FailOpenCauses.Timeout, ProviderKind.Claude));
            Assert.False(File.Exists(rotatedPath));
            Assert.True(File.Exists(target));
            Assert.True(new FileInfo(lockPath).LinkTarget is not null);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void FailOpenLogWriter_refuses_symlinks_and_fifos()
    {
        var work = CreateTempDir();
        try
        {
            var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
            var symDir = Path.Combine(work, "sym-logs");
            _ = Directory.CreateDirectory(symDir);
            var target = Path.Combine(work, "outside.txt");
            File.WriteAllText(target, string.Empty);
            _ = File.CreateSymbolicLink(Path.Combine(symDir, "failopen.log"), target);
            var symWriter = new FailOpenLogWriter(new HooksSettings(n => n == "AW_LOG_DIR" ? symDir : null), clock);
            symWriter.Write(new FailOpenRecord("test", FailOpenCauses.HandlerFault, ProviderKind.Claude));
            Assert.Equal(0, new FileInfo(target).Length);

            if (!OperatingSystem.IsWindows())
            {
                var fifoDir = Path.Combine(work, "fifo-logs");
                _ = Directory.CreateDirectory(fifoDir);
                var fifoPath = Path.Combine(fifoDir, "failopen.log");
                using var mkfifo = Process.Start(new ProcessStartInfo("mkfifo", fifoPath) { UseShellExecute = false })!; // why: test helper creating FIFO
                mkfifo.WaitForExit();
                var fifoWriter = new FailOpenLogWriter(new HooksSettings(n => n == "AW_LOG_DIR" ? fifoDir : null), clock);
                fifoWriter.Write(new FailOpenRecord("test", FailOpenCauses.Timeout, ProviderKind.Claude));
            }
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void HookCostRecorder_records_v1_jsonl_and_consumes_watchdog_marker()
    {
        var work = CreateTempDir();
        try
        {
            var (failOpen, costs, _) = CreateCostHarness(work);
            var sid = SafeId.From("sess-1");
            var callTag = costs.CreateCallTag(sid);
            Assert.NotNull(callTag);

            failOpen.Write(new FailOpenRecord("done-gate", FailOpenCauses.Timeout, ProviderKind.Claude, callTag));
            costs.Record(new HookCostEntry
            {
                Hook = "done-gate",
                EventName = "Stop",
                SessionId = sid,
                Provider = ProviderKind.Claude,
                ExitCode = 0,
                ElapsedMicroseconds = 1234,
                OutputBytes = 10,
                ErrorBytes = 0,
                CallTag = callTag,
            });

            var lines = File.ReadAllLines(Path.Combine(work, "hook-costs", "sess-1.jsonl"));
            _ = Assert.Single(lines);
            using var doc = JsonDocument.Parse(lines[0]);
            Assert.Equal(1, doc.RootElement.GetProperty("v").GetInt32());
            Assert.Equal("done-gate", doc.RootElement.GetProperty("hook").GetString());
            Assert.Equal("ver42", doc.RootElement.GetProperty("hv").GetString());
            Assert.Equal(1, doc.RootElement.GetProperty("wd").GetInt32());
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void HookBudgetGate_skips_only_advisory_hooks_with_enforce_skip()
    {
        var work = CreateTempDir();
        try
        {
            var (_, costs, gate) = CreateCostHarness(work);
            var sid = SafeId.From("sess-1");
            var callTag = costs.CreateCallTag(sid);

            var overDir = Path.Combine(work, "meta", "hook-costs", "over");
            _ = Directory.CreateDirectory(overDir);
            File.WriteAllText(Path.Combine(overDir, "sess-1.sindri-tasks"), "enforce skip\ndurationMs 5000 4000\n");
            File.WriteAllText(Path.Combine(overDir, "sess-1.prompt-sort"), "enforce skip\n");
            File.WriteAllText(Path.Combine(overDir, "sess-1.block-destructive"), "enforce skip\n");

            Assert.True(gate.ShouldSkip(new HookBudgetCheck("sindri-tasks", "UserPromptSubmit", sid, ProviderKind.Claude, callTag)));
            Assert.False(gate.ShouldSkip(new HookBudgetCheck("prompt-sort", "UserPromptSubmit", sid, ProviderKind.Claude, callTag)));
            Assert.False(gate.ShouldSkip(new HookBudgetCheck("block-destructive", "PreToolUse", sid, ProviderKind.Claude, callTag)));

            var lines = File.ReadAllLines(Path.Combine(work, "hook-costs", "sess-1.jsonl"));
            _ = Assert.Single(lines);
            using var doc = JsonDocument.Parse(lines[0]);
            Assert.Equal("sindri-tasks", doc.RootElement.GetProperty("hook").GetString());
            Assert.Equal(1, doc.RootElement.GetProperty("skip").GetInt32());

            var failOpenLog = File.ReadAllText(Path.Combine(work, "logs", "failopen.log"));
            Assert.Contains("\"cause\":\"budget-skip\"", failOpenLog, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void SafeRegularFile_Linux_Arm64_uses_O_NOFOLLOW_not_O_DIRECT()
    {
        Assert.Equal(0x0800 | 0x8000, SafeRegularFile.NonBlockNoFollowFlags(isMacOs: false, Architecture.Arm64));
        Assert.Equal(0x0800 | 0x20000, SafeRegularFile.NonBlockNoFollowFlags(isMacOs: false, Architecture.X64));
        Assert.Equal(0x0004 | 0x0100, SafeRegularFile.NonBlockNoFollowFlags(isMacOs: true, Architecture.Arm64));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task FailOpenPolicy_healthy_later_handler_clears_earlier_IsFailOpen()
    {
        var recorded = new List<FailOpenRecord>();
        var policy = new FailOpenPolicy(new CallbackFailOpenWriter(recorded.Add));
        var envelope = new HookEnvelope
        {
            Provider = ProviderKind.Claude,
            Event = HookEventKind.PreToolUse,
            RawEventName = "PreToolUse",
            CanonicalJson = "{}",
        };

        var handlers = new IHookHandler[]
        {
            new InlineTestHandler("broken-side-effect", HookStage.SideEffect, static () => throw new InvalidOperationException("boom")),
            new InlineTestHandler("healthy-advisory", HookStage.Advisory, static () => HookDecision.NeutralAllow() with { AdditionalContext = "kept-context" }),
        };

        var opts = new HookExecutionOptions { Provider = ProviderKind.Claude, Event = HookEventKind.PreToolUse };
        var ct = TestContext.Current.CancellationToken;
        var allFail = await policy.ExecutePipelineAsync([handlers[0]], envelope, opts, ct);
        Assert.True(allFail.IsFailOpen);
        Assert.Equal(FailOpenCauses.HandlerFault, allFail.FailOpenCause);

        var decision = await policy.ExecutePipelineAsync(handlers, envelope, opts, ct);
        Assert.Equal(2, recorded.Count);
        Assert.False(decision.IsFailOpen);
        Assert.Equal("kept-context", decision.AdditionalContext);
    }

    private sealed class CallbackFailOpenWriter(Action<FailOpenRecord> onWrite) : IFailOpenLogWriter
    {
        public void Write(FailOpenRecord record) => onWrite(record);
    }

    private sealed class InlineTestHandler(string name, HookStage stage, Func<HookDecision> run) : IHookHandler
    {
        public string Name => name;
        public HookStage Stage => stage;
        public bool Handles(HookEnvelope envelope) => true;
        public Task<HookDecision> ExecuteAsync(HookEnvelope envelope, HookExecutionOptions options, CancellationToken cancellationToken) =>
            Task.FromResult(run());
    }

    private static (FailOpenLogWriter FailOpen, HookCostRecorder Costs, HookBudgetGate Gate) CreateCostHarness(string work)
    {
        var hooksDir = Path.Combine(work, "hooks");
        _ = Directory.CreateDirectory(Path.Combine(hooksDir, "lib"));
        File.WriteAllText(Path.Combine(hooksDir, "lib", "VERSION"), "ver42\n");
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
        var settings = new HooksSettings(n => n switch { "AW_STATE_DIR" => work, "AW_HOOKS_DIR" => hooksDir, _ => null });
        var failOpen = new FailOpenLogWriter(settings, clock);
        var costs = new HookCostRecorder(settings, clock);
        return (failOpen, costs, new HookBudgetGate(settings, costs, failOpen));
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"aw-hooks-test-{Path.GetRandomFileName()}");
        _ = Directory.CreateDirectory(dir);
        return dir;
    }
}
