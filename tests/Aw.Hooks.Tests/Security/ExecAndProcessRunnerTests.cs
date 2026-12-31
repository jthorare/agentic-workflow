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
