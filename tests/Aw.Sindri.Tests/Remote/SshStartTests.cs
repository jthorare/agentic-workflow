using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Host.Daemon;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Remote;

/// <summary>Starting serve from an ssh login, through a fake launchctl and busctl. Nothing here loads a job into launchd or changes logind.</summary>
[Lane(TestLane.Integration)]
public sealed class SshStartTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly List<string> _ran = [];
    private readonly Queue<DaemonToolResult> _prints = new();
    private int _bootstrapExit;
    private string _killUserProcesses = "b false";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Plist => Path.Combine(_home.Path, "serve-once.plist");

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task On_macos_serve_runs_once_in_the_owners_login_session()
    {
        _prints.Enqueue(new DaemonToolResult(113, string.Empty, "Could not find service"));
        _prints.Enqueue(Printed(string.Create(CultureInfo.InvariantCulture, $"state = running\n\tpid = {Environment.ProcessId}\n\tlast exit code = (never exited)")));
        var start = Start(isMacOs: true);

        var job = (await start.InLoginSession(Ct))!.Value;

        Assert.Equal((Environment.ProcessId, false), (job.Pid, job.HasExited));
        Assert.Equal(["id -u", $"launchctl print gui/501/{start.Label}", $"launchctl bootout gui/501/{start.Label}", $"launchctl bootstrap gui/501 {Plist}", $"launchctl print gui/501/{start.Label}"], _ran);
        var text = await File.ReadAllTextAsync(Plist, Ct);
        Assert.Contains($"<string>{start.Label}</string>", text, StringComparison.Ordinal);
        Assert.Contains("<string>/opt/sindri</string>\n    <string>serve</string>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("KeepAlive", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SSH_", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_serve_that_ended_at_once_is_reported_with_its_own_error_line()
    {
        var log = Path.Combine(Directory.CreateDirectory(Path.Combine(_home.Path, "logs")).FullName, "serve.log");
        await File.WriteAllTextAsync(log, "SND-LEASE-001 an earlier run\n", Ct);
        _prints.Enqueue(Printed("state = not running\n\tlast exit code = 0"));
        _prints.Enqueue(Printed("state = not running\n\tlast exit code = 2"));

        var job = (await Start(isMacOs: true).InLoginSession(Ct))!.Value;
        await File.AppendAllTextAsync(log, "SND-API-003 the port is taken\n", Ct);

        Assert.True(job.HasExited);
        Assert.Equal("SND-API-003 the port is taken", job.LastError());
    }

    [Fact]
    public async Task A_job_another_start_is_running_is_never_replaced()
    {
        _prints.Enqueue(Printed(string.Create(CultureInfo.InvariantCulture, $"state = running\n\tpid = {Environment.ProcessId}")));

        Assert.Equal(Environment.ProcessId, (await Start(isMacOs: true).InLoginSession(Ct))!.Value.Pid);
        Assert.DoesNotContain(_ran, static c => c.Contains("bootout", StringComparison.Ordinal) || c.Contains("bootstrap", StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_nobody_logged_in_at_the_mac_serve_starts_the_ordinary_way_and_the_keychain_is_named()
    {
        _prints.Enqueue(new DaemonToolResult(113, string.Empty, string.Empty));
        _bootstrapExit = 125;

        Assert.Null(await Start(isMacOs: true).InLoginSession(Ct));
        Assert.Contains("login keychain", await Start(isMacOs: true).Warning(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_linux_only_a_system_that_kills_processes_at_logout_gets_a_warning()
    {
        Assert.Null(await Start(isMacOs: false).InLoginSession(Ct));
        Assert.Null(await Start(isMacOs: false).Warning(Ct));

        _killUserProcesses = "b true";

        Assert.Contains("loginctl enable-linger", await Start(isMacOs: false).Warning(Ct), StringComparison.Ordinal);
        Assert.All(_ran, static c => Assert.StartsWith("busctl get-property ", c, StringComparison.Ordinal));   // it reads the setting and changes nothing
    }

    [Fact]
    public void Two_state_directories_have_two_jobs() =>
        Assert.NotEqual(Start(isMacOs: true).Label, new SshStart(Tool, isMacOs: true, "/opt/sindri", "/another", static _ => null).Label);

    private static DaemonToolResult Printed(string facts) => new(0, "gui/501/job = {\n\t" + facts + "\n}", string.Empty);

    private SshStart Start(bool isMacOs) =>
        new(Tool, isMacOs, "/opt/sindri", _home.Path, static name => name switch { "PATH" => "/usr/bin:/bin", "SSH_CONNECTION" => "1 2 3 4", _ => null });

    private Task<DaemonToolResult> Tool(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        _ran.Add(Path.GetFileName(file) + " " + string.Join(' ', arguments));
        return Task.FromResult(arguments switch
        {
            ["-u"] => new DaemonToolResult(0, "501", string.Empty),
            ["print", ..] => _prints.Dequeue(),
            ["bootstrap", ..] => new DaemonToolResult(_bootstrapExit, string.Empty, string.Empty),
            ["get-property", ..] => new DaemonToolResult(0, _killUserProcesses, string.Empty),
            _ => new DaemonToolResult(0, string.Empty, string.Empty),
        });
    }
}
