using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Host.Daemon;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// 'sindri serve install-daemon' (REQ-11) through a fake launchctl and a temp folder standing in for the user's home: the plist, the load, the replace, the
/// remove, and the refusal on a system that isn't macOS. No test here loads a job into a real launchd or writes under the real home.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ServeDaemonInstallerTests : IDisposable
{
    private const string Sindri = "/Users/owner/.local/bin/sindri";
    private const string Log = "/Users/owner/.agentic-workflow/sindri-app/logs/serve-daemon.log";

    private readonly TempHome _home = new();
    private readonly List<string> _ran = [];
    private int _bootstrapExit;
    private string _uid = "501";

    public void Dispose() => _home.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ServeDaemonInstaller MacOs => new(Tool, isMacOs: true, _home.Path);

    private ServeDaemonInstaller Linux => new(Tool, isMacOs: false, _home.Path);

    private string Plist => Path.Combine(_home.Path, "Library", "LaunchAgents", "dev.sindri.serve.plist");

    private static string? Env(string name) => name switch
    {
        "PATH" => "/opt/homebrew/bin:/usr/bin:/bin",
        "AW_SINDRI_HOME" => "/Users/owner/.agentic-workflow/sindri-app",
        "AW_SINDRI_REMOTE_PORT" => "7494",
        _ => null,
    };

    [Fact]
    public void The_plist_runs_serve_at_login_restarts_it_after_a_crash_and_leaves_a_clean_stop_alone()
    {
        var plan = MacOs.Plan(Sindri, Env, Log).Value;

        Assert.Equal(Plist, plan.Path);
        Assert.Equal(
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key>
              <string>dev.sindri.serve</string>
              <key>ProgramArguments</key>
              <array>
                <string>/Users/owner/.local/bin/sindri</string>
                <string>serve</string>
              </array>
              <key>RunAtLoad</key>
              <true/>
              <key>KeepAlive</key>
              <dict>
                <key>SuccessfulExit</key>
                <false/>
              </dict>
              <key>ThrottleInterval</key>
              <integer>30</integer>
              <key>ProcessType</key>
              <string>Interactive</string>
              <key>EnvironmentVariables</key>
              <dict>
                <key>PATH</key>
                <string>/opt/homebrew/bin:/usr/bin:/bin</string>
                <key>AW_SINDRI_HOME</key>
                <string>/Users/owner/.agentic-workflow/sindri-app</string>
                <key>AW_SINDRI_REMOTE_PORT</key>
                <string>7494</string>
              </dict>
              <key>StandardOutPath</key>
              <string>/Users/owner/.agentic-workflow/sindri-app/logs/serve-daemon.log</string>
              <key>StandardErrorPath</key>
              <string>/Users/owner/.agentic-workflow/sindri-app/logs/serve-daemon.log</string>
            </dict>
            </plist>

            """, plan.Plist);
        Assert.Equal(["/bin/launchctl bootout gui/<uid>/dev.sindri.serve", "/bin/launchctl bootstrap gui/<uid> " + Plist], plan.Commands);
        Assert.False(File.Exists(Plist));   // a plan writes nothing
        Assert.Empty(_ran);
    }

    [Fact]
    public void A_path_with_xml_characters_is_escaped()
    {
        var plan = MacOs.Plan("/Users/a&b/<sindri>", static _ => null, "/tmp/\"log\"").Value;

        Assert.Contains("<string>/Users/a&amp;b/&lt;sindri&gt;</string>", plan.Plist, StringComparison.Ordinal);
        Assert.Contains("<string>/tmp/&quot;log&quot;</string>", plan.Plist, StringComparison.Ordinal);
        Assert.DoesNotContain("EnvironmentVariables", plan.Plist, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Install_writes_the_plist_boots_the_old_job_out_and_loads_the_new_one_into_the_users_domain()
    {
        var installer = MacOs;
        var plan = installer.Plan(Sindri, Env, Log).Value;

        var installed = await installer.Install(plan, Ct);

        Assert.True(installed.IsSuccess);
        Assert.Equal(plan.Plist, await File.ReadAllTextAsync(Plist, Ct));
        Assert.Equal(["/usr/bin/id -u", "/bin/launchctl bootout gui/501/dev.sindri.serve", "/bin/launchctl bootstrap gui/501 " + Plist], _ran);
        Assert.False(File.Exists(Plist + ".tmp"));
    }

    [Fact]
    public async Task Install_twice_replaces_the_plist_and_loads_it_again()
    {
        var installer = MacOs;
        _ = await installer.Install(installer.Plan(Sindri, Env, Log).Value, Ct);
        var changed = installer.Plan("/opt/sindri/bin/sindri", Env, Log).Value;

        var again = await installer.Install(changed, Ct);

        Assert.True(again.IsSuccess);
        Assert.Contains("/opt/sindri/bin/sindri", await File.ReadAllTextAsync(Plist, Ct), StringComparison.Ordinal);
        Assert.Equal(2, _ran.Count(static c => c.StartsWith("/bin/launchctl bootstrap ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_load_that_launchd_refuses_is_SND_REMOTE_006_with_what_it_said()
    {
        _bootstrapExit = 5;
        var installer = MacOs;

        var installed = await installer.Install(installer.Plan(Sindri, Env, Log).Value, Ct);

        Assert.Equal(SindriErrors.RemoteDaemonUnavailable.Code, installed.Error.Code);
        Assert.Contains("exit 5: Bootstrap failed: 5: Input/output error", installed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_user_id_means_nothing_is_written_or_loaded()
    {
        _uid = "not a number";
        var installer = MacOs;

        var installed = await installer.Install(installer.Plan(Sindri, Env, Log).Value, Ct);

        Assert.Equal(SindriErrors.RemoteDaemonUnavailable.Code, installed.Error.Code);
        Assert.False(File.Exists(Plist));
        Assert.Equal(["/usr/bin/id -u"], _ran);
    }

    [Fact]
    public async Task Remove_boots_the_job_out_deletes_the_plist_and_can_be_run_again()
    {
        var installer = MacOs;
        _ = await installer.Install(installer.Plan(Sindri, Env, Log).Value, Ct);
        _ran.Clear();

        var removed = await installer.Remove(Ct);
        var again = await installer.Remove(Ct);

        Assert.True(removed.Value);
        Assert.False(again.Value);
        Assert.False(File.Exists(Plist));
        Assert.Equal(["/usr/bin/id -u", "/bin/launchctl bootout gui/501/dev.sindri.serve", "/usr/bin/id -u", "/bin/launchctl bootout gui/501/dev.sindri.serve"], _ran);
    }

    [Fact]
    public async Task On_linux_every_step_is_refused_and_nothing_runs_or_is_written()
    {
        var installer = Linux;

        var plan = installer.Plan(Sindri, Env, Log);
        var removed = await installer.Remove(Ct);

        Assert.Equal(SindriErrors.RemoteDaemonUnavailable.Code, plan.Error.Code);
        Assert.Contains("this isn't macOS: nothing was installed", plan.Error.Message, StringComparison.Ordinal);
        Assert.Equal(SindriErrors.RemoteDaemonUnavailable.Code, removed.Error.Code);
        Assert.Empty(_ran);
        Assert.False(Directory.Exists(Path.Combine(_home.Path, "Library")));
    }

    [Fact]
    public async Task The_verb_on_linux_exits_2_with_the_code_and_the_fix()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await ServeDaemonVerb.Run([], Env, Linux, (stdout, stderr), Ct);

        Assert.Equal(2, exit);
        Assert.StartsWith("SND-REMOTE-006: ", stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains("fix: start serve yourself with 'sindri --headless'", stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(stdout.ToString());
    }

    [Fact]
    public async Task The_verb_installs_dry_runs_and_removes_on_macos()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var dry = await ServeDaemonVerb.Run(["--dry-run"], Env, MacOs, (stdout, stderr), Ct);
        var nothingYet = File.Exists(Plist) || _ran.Count > 0;
        var install = await ServeDaemonVerb.Run([], Env, MacOs, (stdout, stderr), Ct);
        var dryRemove = await ServeDaemonVerb.Run(["--remove", "--dry-run"], Env, MacOs, (stdout, stderr), Ct);
        var stillThere = File.Exists(Plist);
        var remove = await ServeDaemonVerb.Run(["--remove"], Env, MacOs, (stdout, stderr), Ct);
        var bad = await ServeDaemonVerb.Run(["--force"], Env, MacOs, (stdout, stderr), Ct);

        Assert.Equal((0, 0, 0, 0, 2), (dry, install, dryRemove, remove, bad));
        Assert.False(nothingYet);
        Assert.True(stillThere);
        Assert.False(File.Exists(Plist));
        Assert.Contains("would write: " + Plist, stdout.ToString(), StringComparison.Ordinal);
        Assert.Contains("installed " + Plist, stdout.ToString(), StringComparison.Ordinal);
        Assert.Contains("removed " + Plist, stdout.ToString(), StringComparison.Ordinal);
        Assert.Equal(ServeDaemonVerb.Usage + Environment.NewLine, stderr.ToString());
    }

    private Task<DaemonToolResult> Tool(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        _ran.Add(file + " " + string.Join(' ', arguments));
        return Task.FromResult(arguments switch
        {
            ["-u"] => new DaemonToolResult(0, _uid, string.Empty),
            ["bootout", ..] => new DaemonToolResult(_ran.Count(static c => c.Contains(" bootstrap ", StringComparison.Ordinal)) == 0 ? 3 : 0, string.Empty, "Boot-out failed: 3: No such process"),
            ["bootstrap", ..] => new DaemonToolResult(_bootstrapExit, string.Empty, _bootstrapExit == 0 ? string.Empty : "Bootstrap failed: 5: Input/output error"),
            _ => new DaemonToolResult(-1, string.Empty, "unexpected tool call"),
        });
    }
}
