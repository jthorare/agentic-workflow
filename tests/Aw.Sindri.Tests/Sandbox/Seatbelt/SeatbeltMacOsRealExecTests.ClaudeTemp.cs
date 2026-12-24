using System.Globalization;
using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sandbox.Seatbelt;

/// <summary>Issue 6230: Claude Code's own temp folder, made before each command, is in the launch's private temp folder.</summary>
public sealed partial class SeatbeltMacOsRealExecTests
{
    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_lets_claude_code_make_its_temp_folder_in_the_launchs_own()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var ct = TestContext.Current.CancellationToken;
        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var fixture = await CreateFixtureAsync(processes, ct);
        var built = sandbox.Plan(fixture.Request);
        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
        secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });
        var temp = SandboxPaths.SeatbeltTemp(built.Value.Launch);
        var others = "/private/tmp/sindri-probe-" + RealTime.NewGuid().ToString("N");
        try
        {
            var wrapped = sandbox.Wrap(built.Value, ["/bin/sh", "-c", ClaudeTempScript(temp, others)]);
            Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);

            var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(15));
            Assert.True(run.Succeeded, string.Create(CultureInfo.InvariantCulture, $"claude temp check failed (exit {run.ExitCode}): stdout={run.Output} stderr={run.Error}"));
            var mode = processes.Run("/usr/bin/stat", ["-f", "%Lp", temp], TimeSpan.FromSeconds(10));
            Assert.Equal("700", mode.Output.Trim());
        }
        finally
        {
            sandbox.Discard(built.Value);
        }
    }

    // The socket has the longest name a tool under that folder is known to make: .NET's 'CoreFxPipe_' with 32 hex digits.
    private static string ClaudeTempScript(string temp, string others)
    {
        var q = SandboxCanaries.Quote;
        var socket = "\"$d/CoreFxPipe_" + new string('a', 32) + "\"";
        return string.Join('\n', [
            "fail() { echo \"$1\"; exit 1; }",
            $"[ \"$CLAUDE_CODE_TMPDIR\" = {q(temp)} ] || fail \"CLAUDE_CODE_TMPDIR is '$CLAUDE_CODE_TMPDIR'\"",
            "d=\"$CLAUDE_CODE_TMPDIR/claude-$(id -u)\"",
            "/bin/mkdir -p \"$d/a-worktree\" || fail 'cannot make the folder'",
            $"/usr/bin/perl -MIO::Socket::UNIX -e 'IO::Socket::UNIX->new(Type => SOCK_STREAM, Local => $ARGV[0], Listen => 1) or die $!' {socket} || fail 'cannot bind a socket there'",
            $"/bin/mkdir {q(others)} 2>/dev/null && fail 'made a folder in the shared /private/tmp'",
            "exit 0",
        ]);
    }
}
