using System.Globalization;
using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Testing.Sandbox;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sandbox.Seatbelt;

/// <summary>
/// Real macOS <c lang="text">sandbox-exec</c> E2E regression test: proves a Seatbelt plan whose worktree, run directory, and HOME sit under a denied home
/// passes <see cref="SeatbeltSandbox.SelfCheck"/> (including <c lang="text">getcwd()</c> inside the worktree) while keeping sibling private files strictly unreadable.
/// </summary>
[Lane(TestLane.Integration)]
public sealed partial class SeatbeltMacOsRealExecTests : IDisposable
{
    private readonly string _temp;
    private readonly string _root;

    public SeatbeltMacOsRealExecTests()
    {
        var baseTemp = OperatingSystem.IsMacOS() ? "/private/tmp" : Path.GetTempPath();
        _temp = Path.Combine(baseTemp, "aw-sb-real-" + RealTime.NewGuid().ToString("N")[..8]);
        _ = Directory.CreateDirectory(_temp);
        _root = SeatbeltProfile.MacOsCanonical(_temp);
    }

    public void Dispose()
    {
        foreach (var dir in new[] { _root, _temp })   // why: off macOS the canonical root is another path than the one made, and only the made one exists (the CI tmp-leak check caught it)
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_passes_selfcheck_and_getcwd_while_blocking_private_siblings()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var probe = sandbox.Probe();
        Assert.True(probe.IsSuccess, probe.IsError ? probe.Error.Message : string.Empty);

        var fixture = await CreateFixtureAsync(processes, TestContext.Current.CancellationToken);
        var built = sandbox.Plan(fixture.Request);
        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
        secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });

        try
        {
            var check = await sandbox.SelfCheck(built.Value, TestContext.Current.CancellationToken);
            Assert.True(check.IsSuccess, check.IsError ? check.Error.Message : string.Empty);

            var wrapped = sandbox.Wrap(built.Value, ["/bin/sh", "-c", VerificationScript(fixture)]);
            Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);

            var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(15));
            Assert.True(run.Succeeded, string.Create(CultureInfo.InvariantCulture, $"sandbox-exec failed (exit {run.ExitCode}): stdout={run.Output} stderr={run.Error}"));
        }
        finally
        {
            sandbox.Discard(built.Value);
        }
    }

    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_for_antigravity_binds_loopback_while_keeping_external_network_denied()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var fixture = await CreateFixtureAsync(processes, TestContext.Current.CancellationToken);
        var built = sandbox.Plan(fixture.Request with { Target = AgentId.From("antigravity") });
        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
        secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });

        try
        {
            var check = await sandbox.SelfCheck(built.Value, TestContext.Current.CancellationToken);
            Assert.True(check.IsSuccess, check.IsError ? check.Error.Message : string.Empty);

            var wrapped = sandbox.Wrap(built.Value, ["/bin/sh", "-c", "/usr/bin/perl -MIO::Socket::INET -e 'my $s = IO::Socket::INET->new(LocalAddr => \"127.0.0.1\", LocalPort => 0, Listen => 1, Proto => \"tcp\") or die $!; my $c = IO::Socket::INET->new(PeerAddr => \"127.0.0.1\", PeerPort => $s->sockport(), Proto => \"tcp\") or die $!;' && /usr/bin/script -q /dev/null /usr/bin/true"]);
            Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);

            var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(15));
            Assert.True(run.Succeeded, string.Create(CultureInfo.InvariantCulture, $"antigravity loopback/pty failed (exit {run.ExitCode}): {run.Error}"));
        }
        finally
        {
            sandbox.Discard(built.Value);
        }
    }

    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_resolves_realpath_of_cs_bin_stamp_and_runs_mktemp_without_tmpdir()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var fixture = await CreateFixtureAsync(processes, TestContext.Current.CancellationToken);
        var csBin = fixture.Request.Host.StateDir + "/bin/cs/stamp-1";
        _ = Directory.CreateDirectory(csBin);
        var fakeSindri = csBin + "/sindri";
        await File.WriteAllTextAsync(fakeSindri, "#!/bin/sh\necho ok\n", TestContext.Current.CancellationToken);
        var request = fixture.Request with { Host = fixture.Request.Host with { CsBinDir = csBin } };
        var built = sandbox.Plan(request);
        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
        secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });

        try
        {
            var check = await sandbox.SelfCheck(built.Value, TestContext.Current.CancellationToken);
            Assert.True(check.IsSuccess, check.IsError ? check.Error.Message : string.Empty);

            var wrapped = sandbox.Wrap(built.Value, ["/bin/sh", "-c", CsBinVerificationScript(fakeSindri)]);
            Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);

            var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(15));
            Assert.True(run.Succeeded, string.Create(CultureInfo.InvariantCulture, $"cs-bin realpath/mktemp failed (exit {run.ExitCode}): stdout={run.Output} stderr={run.Error}"));
        }
        finally
        {
            sandbox.Discard(built.Value);
        }
    }

    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_allows_msbuild_and_mtp_tmp_pipes_and_nested_nuget_realpath_while_blocking_other_tmp_sockets()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var fixture = await CreateFixtureAsync(processes, TestContext.Current.CancellationToken);
        var analyzerDll = fixture.Home + "/.nuget/packages/sample/1.0.0/analyzer.dll";
        _ = Directory.CreateDirectory(Path.GetDirectoryName(analyzerDll)!);
        await File.WriteAllTextAsync(analyzerDll, "dll", TestContext.Current.CancellationToken);
        var built = sandbox.Plan(fixture.Request);
        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
        secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });

        try
        {
            var check = await sandbox.SelfCheck(built.Value, TestContext.Current.CancellationToken);
            Assert.True(check.IsSuccess, check.IsError ? check.Error.Message : string.Empty);

            var wrapped = sandbox.Wrap(built.Value, ["/bin/sh", "-c", DotnetPipeAndNugetScript(fixture.Home, analyzerDll)]);
            Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);

            var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(15));
            Assert.True(run.Succeeded, string.Create(CultureInfo.InvariantCulture, $"dotnet pipe/nuget verification failed (exit {run.ExitCode}): stdout={run.Output} stderr={run.Error}"));
        }
        finally
        {
            sandbox.Discard(built.Value);
        }
    }

    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_opens_every_folder_above_the_agents_files_and_refuses_to_change_them()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "needs sandbox-exec, which only a Mac has");

        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var fixture = await CreateFixtureAsync(processes, TestContext.Current.CancellationToken);
        var built = sandbox.Plan(fixture.Request);
        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
        secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });
        var area = fixture.Request.Paths.RunArea;
        var files = area + "/agent-files";
        var settings = files + "/x.settings.json";
        _ = Directory.CreateDirectory(files);
        await File.WriteAllTextAsync(settings, "{}", TestContext.Current.CancellationToken);

        try
        {
            var wrapped = sandbox.Wrap(built.Value, ["/bin/sh", "-c", AgentFilesScript(area, files, settings)]);
            Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);

            var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(15));
            Assert.True(run.Succeeded, string.Create(CultureInfo.InvariantCulture, $"agent files check failed (exit {run.ExitCode}): stdout={run.Output} stderr={run.Error}"));
        }
        finally
        {
            sandbox.Discard(built.Value);
        }
    }

    // Issue 6167: the check that would have caught it. The session home is where the settings file was: a folder above it is closed to a look.
    [Fact]
    [SupportedOSPlatform("macos")]
    public async Task Real_sandbox_exec_path_look_canary_fails_on_a_folder_under_one_it_cannot_examine()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "needs sandbox-exec, which only a Mac has");

        var processes = new SandboxProcesses();
        var options = new SeatbeltOptions("/usr/bin/sandbox-exec", "/usr/bin/git", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
        var secrets = new LaunchSecretRegistry();
        var sandbox = new SeatbeltSandbox(options, processes, secrets, new FakeTimeProvider(), _ => 51234, SandboxPaths.SeatbeltTemp);
        var fixture = await CreateFixtureAsync(processes, TestContext.Current.CancellationToken);
        var built = sandbox.Plan(fixture.Request);
        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : string.Empty);
        secrets.Put(built.Value.Launch, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "test-launch-secret-value" });
        var sessionHome = SessionHomePaths.For(fixture.SindriHome, built.Value.Launch);
        _ = Directory.CreateDirectory(sessionHome);

        try
        {
            var check = await sandbox.SelfCheck(built.Value, TestContext.Current.CancellationToken);
            Assert.True(check.IsSuccess, check.IsError ? check.Error.Message : string.Empty);

            var movedBack = built.Value with { AgentFiles = [sessionHome + "/moved-back.settings.json"] };
            var canary = SandboxCanaries.For(movedBack, seatbelt: true).Single(c => string.Equals(c.Reason, SandboxReasons.PathLook, StringComparison.Ordinal));
            var wrapped = sandbox.Wrap(built.Value, ["/bin/sh", "-c", canary.Script]);
            Assert.True(wrapped.IsSuccess, wrapped.IsError ? wrapped.Error.Message : string.Empty);

            var run = processes.Run(wrapped.Value[0], [.. wrapped.Value.Skip(1)], TimeSpan.FromSeconds(15));
            Assert.False(run.Succeeded);
            Assert.Contains($"cannot examine {SessionHomePaths.Sessions(fixture.SindriHome)},", run.Output, StringComparison.Ordinal);
        }
        finally
        {
            sandbox.Discard(built.Value);
        }
    }

    private static string AgentFilesScript(string area, string files, string settings)
    {
        var q = SandboxCanaries.Quote;
        List<string> lines = ["fail() { echo \"$1\"; exit 1; }"];
        for (var folder = files; folder.Length > 1; folder = folder[..folder.LastIndexOf('/')])
        {
            lines.Add($"/usr/bin/stat {q(folder)} >/dev/null || fail {q("cannot examine " + folder)}");
        }

        lines.Add($"[ \"$(cat {q(settings)})\" = '{{}}' ] || fail 'cannot read the settings file'");
        lines.Add($"( echo x > {q(settings)} ) 2>/dev/null && fail 'wrote the settings file'");
        lines.Add($"( : > {q(files + "/new")} ) 2>/dev/null && fail 'made a file beside it'");
        lines.Add($"rm -f {q(settings)} 2>/dev/null; [ -f {q(settings)} ] || fail 'deleted the settings file'");
        lines.Add($"mv {q(settings)} {q(settings + ".bak")} 2>/dev/null && fail 'renamed the settings file'");
        for (var folder = files; folder.Length > area.LastIndexOf("/workflow/", StringComparison.Ordinal); folder = folder[..folder.LastIndexOf('/')])
        {
            lines.Add($"mv {q(folder)} {q(folder + ".bak")} 2>/dev/null && fail {q("renamed " + folder)}");
        }

        lines.Add("exit 0");
        return string.Join('\n', lines);
    }

    private static string DotnetPipeAndNugetScript(string home, string analyzerDll)
    {
        var guid = RealTime.NewGuid().ToString("N");
        var msbuildSock = "/tmp/MSBuild" + guid[..8];
        var mtpSock = "/tmp/" + guid;
        var blockedSock = "/tmp/not-allowed-" + guid[..8] + ".sock";
        return string.Join('\n', [
            "set -e",
            $"r=$(/usr/bin/perl -MCwd=realpath -e 'print realpath($ARGV[0]) // die $!' {SandboxCanaries.Quote(analyzerDll)})",
            $"[ \"$r\" = {SandboxCanaries.Quote(analyzerDll)} ] || {{ echo \"bad nuget realpath: $r\"; exit 1; }}",
            $"ls {SandboxCanaries.Quote(home + "/.nuget")} >/dev/null 2>&1 && {{ echo \"parent .nuget should not be listable\"; exit 1; }}",
            $"/usr/bin/perl -MIO::Socket::UNIX -e 'my $s = IO::Socket::UNIX->new(Type => SOCK_STREAM, Local => $ARGV[0], Listen => 1) or die $!; unlink $ARGV[0];' {SandboxCanaries.Quote(msbuildSock)}",
            $"/usr/bin/perl -MIO::Socket::UNIX -e 'my $s = IO::Socket::UNIX->new(Type => SOCK_STREAM, Local => $ARGV[0], Listen => 1) or die $!; unlink $ARGV[0];' {SandboxCanaries.Quote(mtpSock)}",
            $"/usr/bin/perl -MIO::Socket::UNIX -e 'my $s = IO::Socket::UNIX->new(Type => SOCK_STREAM, Local => $ARGV[0], Listen => 1); if ($s) {{ unlink $ARGV[0]; exit 0; }} exit 1;' {SandboxCanaries.Quote(blockedSock)} && {{ echo \"unexpected tmp socket succeeded\"; exit 1; }}",
            "/usr/bin/security list-keychains >/dev/null 2>&1 && { echo \"/usr/bin/security should be denied\"; exit 1; }",
            "exit 0",
        ]);
    }

    private static string CsBinVerificationScript(string fakeSindri) => string.Join('\n', [
        "set -e",
        $"r=$(/usr/bin/perl -MCwd=realpath -e 'print realpath($ARGV[0]) // die $!' {SandboxCanaries.Quote(fakeSindri)})",
        $"[ \"$r\" = {SandboxCanaries.Quote(fakeSindri)} ] || {{ echo \"bad realpath: $r\"; exit 1; }}",
        "unset TMPDIR",
        "d=$(mktemp -d)",
        "[ -d \"$d\" ] || { echo \"mktemp failed: $d\"; exit 1; }",
        "rmdir \"$d\"",
        "h=$(/bin/zsh -c 'cat <<HEREDOC\nhello-heredoc\nHEREDOC')",
        "[ \"$h\" = \"hello-heredoc\" ] || { echo \"zsh heredoc failed: $h\"; exit 1; }",
    ]);

    private Task<RealExecFixture> CreateFixtureAsync(SandboxProcesses processes, CancellationToken ct) => CreateFixtureUnderAsync(_root, _root + "/home", processes, ct);

    private static async Task<RealExecFixture> CreateFixtureUnderAsync(string root, string repoHome, SandboxProcesses processes, CancellationToken ct)
    {
        var home = root + "/home";
        var stateDir = home + "/.agentic-workflow";
        var sindriHome = stateDir + "/sindri-app";
        var area = sindriHome + "/workflow/areas/run-1";
        var runDir = sindriHome + "/workflow/runs/x/s/1";
        var repo = repoHome + "/personal/repo";
        var worktree = repo + "/.claude/worktrees/wf-real";
        var sshKey = home + "/.ssh/id_ed25519";
        var sindriDb = sindriHome + "/control.sqlite";

        _ = Directory.CreateDirectory(home + "/.ssh");
        await File.WriteAllTextAsync(sshKey, "PRIVATE-SSH-KEY-CONTENT", ct);
        _ = Directory.CreateDirectory(sindriHome);
        await File.WriteAllTextAsync(sindriDb, "PRIVATE-SINDRI-DB", ct);
        _ = Directory.CreateDirectory(area);
        _ = Directory.CreateDirectory(runDir);
        _ = Directory.CreateDirectory(repo);
        await InitGitWorktreeAsync(processes, repo, worktree, ct);

        var host = SandboxRequests.Host with
        {
            Home = home,
            StateDir = stateDir,
            SindriHome = sindriHome,
            CsBinDir = string.Empty,
            IsMacOs = true,
            Environment = BuildHostEnvironment(),
            OtherHomes = [],
        };
        var request = SandboxRequests.WriteScope with
        {
            Launch = LaunchId.From("LCH-" + new string('e', 32)),
            Paths = new SandboxPaths(repo, repo + "/.git", worktree, runDir, area),
            Policy = new StepPolicy([], StepPermissionMode.Default, worktree),
            Host = host,
            Login = null,
        };
        return new RealExecFixture(home, sindriHome, worktree, sshKey, sindriDb, request);
    }

    private static Dictionary<string, string> BuildHostEnvironment()
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal) { ["PATH"] = "/usr/local/bin:/usr/bin:/bin", ["LANG"] = "C.UTF-8" };
        if (Environment.GetEnvironmentVariable("TMPDIR") is { Length: > 0 } tmpDir)
        {
            env["TMPDIR"] = tmpDir;
        }

        return env;
    }

    private static async Task InitGitWorktreeAsync(SandboxProcesses processes, string repo, string worktree, CancellationToken ct)
    {
        RunGit(processes, repo, "init", "-q");
        RunGit(processes, repo, "config", "user.email", "test@example.com");
        RunGit(processes, repo, "config", "user.name", "Test");
        await File.WriteAllTextAsync(repo + "/README.md", "hello\n", ct);
        RunGit(processes, repo, "add", "README.md");
        RunGit(processes, repo, "-c", "commit.gpgsign=false", "commit", "-q", "-m", "init");
        _ = Directory.CreateDirectory(repo + "/.claude/worktrees");
        RunGit(processes, repo, "worktree", "add", "-q", "-b", "sindri/x/1/work", worktree);
    }

    private static string VerificationScript(RealExecFixture f) => string.Join('\n', [
        "set -e",
        "p=$(pwd)",
        $"[ \"$p\" = {SandboxCanaries.Quote(f.Worktree)} ] || {{ echo \"wrong pwd: $p\"; exit 1; }}",
        "g=$(command -v git)",
        $"[ \"$g\" = {SandboxCanaries.Quote(f.Request.Paths.RunArea + "/shims/git")} ] || {{ echo \"git shim not active: $g\"; exit 1; }}",
        $"[ ! -e {SandboxCanaries.Quote(f.SshKey)} ] || {{ echo \"ssh key visible\"; exit 1; }}",
        $"cat {SandboxCanaries.Quote(f.SshKey)} >/dev/null 2>&1 && {{ echo \"ssh key readable\"; exit 1; }}",
        $"[ ! -e {SandboxCanaries.Quote(f.SindriDb)} ] || {{ echo \"sindri db visible\"; exit 1; }}",
        $"cat {SandboxCanaries.Quote(f.SindriDb)} >/dev/null 2>&1 && {{ echo \"sindri db readable\"; exit 1; }}",
        $"ls {SandboxCanaries.Quote(f.Home)} >/dev/null 2>&1 && {{ echo \"home listable\"; exit 1; }}",
        $"ls {SandboxCanaries.Quote(f.SindriHome)} >/dev/null 2>&1 && {{ echo \"sindri home listable\"; exit 1; }}",
        "mkdir -p \"$AW_LOG_DIR\" && printf 'ok\\n' >> \"$AW_LOG_DIR/failopen.log\" && grep -q '^ok$' \"$AW_LOG_DIR/failopen.log\" && rm -f \"$AW_LOG_DIR/failopen.log\"",
        "exit 0",
    ]);

    private static void RunGit(SandboxProcesses processes, string repo, params string[] args)
    {
        var result = processes.Run("/usr/bin/git", ["-C", repo, .. args], TimeSpan.FromSeconds(10));
        Assert.True(result.Succeeded, $"git {string.Join(' ', args)} failed: {result.Error}");
    }

    private sealed record RealExecFixture(string Home, string SindriHome, string Worktree, string SshKey, string SindriDb, SandboxRequest Request);
}
