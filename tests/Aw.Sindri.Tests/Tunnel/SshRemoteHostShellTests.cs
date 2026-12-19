using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Tunnel;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>ssh as the tunnel runs it: which argv goes out, which answers are an answer, and which failure the person reads (tunnel design 1 to 4).</summary>
public sealed class SshRemoteHostShellTests
{
    private const string StatusJson = """{"enabled":true,"running":true,"listening":true,"remotePort":7411,"installId":"0123456789abcdef0123456789abcdef","version":"dev","tunnel":"ssh -N -L 7411:127.0.0.1:7411 joi@box","url":"http://127.0.0.1:7411/app","devices":[]}""";
    private const string PairJson = "{\"code\":\"ABCDE-FGHJK-MNPQR-STVWX-YZ0123\",\"expiresAt\":\"2026-12-18T10:00:00Z\"}";

    private static readonly SshHost _box = SshHost.Parse("box").Value;
    private static readonly TunnelSettings _settings = new("/unused/hosts", SshConfig: null, UserSshDirectory: "/unused/.ssh");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Status_runs_ssh_with_the_status_command_argv_and_reads_the_state_ignoring_unknown_members()
    {
        var runner = new FakeToolRunner(Exited(0, StatusJson));

        var state = await Shell(runner).Status(_box, Token);

        Assert.Equal(new HostRemoteState(Enabled: true, Running: true, Listening: true, RemotePort: 7411, Install: "0123456789abcdef0123456789abcdef"), state.Value);
        var call = Assert.Single(runner.Calls);
        Assert.Equal("ssh", call.FileName);
        Assert.Equal(SshArgv.Command(_box, config: null, SshArgv.StatusCommand), call.Arguments);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_non_zero_exit_with_readable_json_is_still_an_answer()
    {
        var state = await Shell(new FakeToolRunner(Exited(1, """{"enabled":null,"running":false,"listening":false,"remotePort":null,"installId":null,"version":null,"tunnel":null,"url":null,"devices":[]}"""))).Status(_box, Token);

        Assert.Equal(new HostRemoteState(Enabled: false, Running: false, Listening: false, RemotePort: null, Install: null), state.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Exit_255_is_classified_from_sshs_own_stderr()
    {
        var state = await Shell(new FakeToolRunner(Exited(255, string.Empty, "Host key verification failed."))).Status(_box, Token);

        Assert.Equal(SindriErrors.SshHostKey.Code, state.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Exit_127_means_no_sindri_on_the_host_and_names_the_host()
    {
        var state = await Shell(new FakeToolRunner(Exited(127, string.Empty, "sh: sindri: not found"))).Status(_box, Token);

        Assert.Equal(SindriErrors.RemoteSindriMissing.Code, state.Error.Code);
        Assert.Contains("box", state.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_ssh_on_this_machine_is_ssh_missing()
    {
        var state = await Shell(new FakeToolRunner(ToolRun.Missing)).Status(_box, Token);

        Assert.Equal(SindriErrors.SshMissing.Code, state.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_ssh_that_runs_out_of_time_is_unreachable()
    {
        var state = await Shell(new FakeToolRunner(ToolRun.TimedOut)).Status(_box, Token);

        Assert.Equal(SindriErrors.SshUnreachable.Code, state.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hosts_sindri_without_the_remote_verb_is_an_unreadable_answer_that_carries_its_error_line()
    {
        var state = await Shell(new FakeToolRunner(Exited(2, string.Empty, "SND-CLI-001 unknown verb 'remote'"))).Status(_box, Token);

        Assert.Equal(SindriErrors.RemoteAnswerUnreadable.Code, state.Error.Code);
        Assert.Contains("SND-CLI-001 unknown verb 'remote'", state.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pair_runs_the_pair_command_and_returns_the_code_without_ever_printing_it()
    {
        var runner = new FakeToolRunner(Exited(0, PairJson));

        var code = (await Shell(runner).Pair(_box, Token)).Value;

        Assert.Equal("ABCDE-FGHJK-MNPQR-STVWX-YZ0123", code.Value);
        Assert.DoesNotContain("ABCDE", code.ToString(), StringComparison.Ordinal);
        var call = Assert.Single(runner.Calls);
        Assert.Equal(SshArgv.Command(_box, config: null, SshArgv.PairCommand), call.Arguments);
        Assert.DoesNotContain(call.Arguments, static a => a.Contains("ABCDE", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_pairing_is_an_unreadable_answer()
    {
        var paired = await Shell(new FakeToolRunner(Exited(2, string.Empty, "SND-REMOTE-001 pairing is off"))).Pair(_box, Token);

        Assert.Equal(SindriErrors.RemoteAnswerUnreadable.Code, paired.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resolve_reads_ssh_G_output_and_a_failed_ssh_is_unreachable()
    {
        var runner = new FakeToolRunner(Exited(0, "user joi\nhostname box.example\nport 2222\n"));

        var resolved = await Shell(runner).Resolve(_box, Token);
        var failed = await Shell(new FakeToolRunner(Exited(255, string.Empty, "ssh: Could not resolve hostname box"))).Resolve(_box, Token);

        Assert.Equal(new SshResolved("box.example", "joi", 2222), resolved.Value);
        Assert.Equal(SshArgv.Resolve(_box, config: null), Assert.Single(runner.Calls).Arguments);
        Assert.Equal(SindriErrors.SshUnreachable.Code, failed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_banner_line_before_the_json_does_not_stop_status_or_pair()
    {
        var state = await Shell(new FakeToolRunner(Exited(0, "Welcome to box\nlast login: today\n" + StatusJson + "\n"))).Status(_box, Token);
        var code = await Shell(new FakeToolRunner(Exited(0, "Welcome to box\n" + PairJson + "\n"))).Pair(_box, Token);

        Assert.Equal(7411, state.Value.RemotePort);
        Assert.Equal("ABCDE-FGHJK-MNPQR-STVWX-YZ0123", code.Value.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pair_answer_this_build_cant_read_never_puts_the_code_in_the_message_or_argv()
    {
        var runner = new FakeToolRunner(Exited(0, "welcome\n{\"kode\":\"ABCDE-FGHJK-MNPQR-STVWX-YZ0123\"}\n"));

        var paired = await Shell(runner).Pair(_box, Token);

        Assert.Equal(SindriErrors.RemoteAnswerUnreadable.Code, paired.Error.Code);
        Assert.Contains("nothing on stderr", paired.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ABCDE", paired.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("FGHJK", paired.Error.Message, StringComparison.Ordinal);
        Assert.All(runner.Calls, static c => Assert.DoesNotContain(c.Arguments, static a => a.Contains("ABCDE", StringComparison.Ordinal)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_pair_that_printed_the_code_on_stdout_quotes_only_stderr()
    {
        var withStderr = await Shell(new FakeToolRunner(Exited(2, PairJson, "SND-REMOTE-001 pairing is off"))).Pair(_box, Token);
        var without = await Shell(new FakeToolRunner(Exited(2, PairJson))).Pair(_box, Token);

        Assert.Contains("SND-REMOTE-001 pairing is off", withStderr.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ABCDE", withStderr.Error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing on stderr", without.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ABCDE", without.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task What_the_host_wrote_is_cleaned_before_it_reaches_a_message()
    {
        var state = await Shell(new FakeToolRunner(Exited(2, string.Empty, "\u001b[31mboom\u001b[0m\u0007 " + new string('x', 5000)))).Status(_box, Token);

        Assert.DoesNotContain(state.Error.Message, static c => char.IsControl(c));
        Assert.True(state.Error.Message.Length < 500);
    }

    private static ToolRun Exited(int code, string output, string error = "") => new(ToolOutcome.Exited, code, output, error);

    private static SshRemoteHostShell Shell(FakeToolRunner runner) => new(runner, new FakeProcessProbe(), _settings);

    [Fact, Trait("Lane", "unit")]
    public async Task A_login_shell_that_cant_run_the_command_is_named_as_that_and_never_as_update_sindri()
    {
        var state = await Shell(new FakeToolRunner(Exited(1, string.Empty, "PATH=/home/joi/.local/bin:/usr/bin: Command not found."))).Status(_box, Token);

        Assert.Equal(SindriErrors.RemoteAnswerUnreadable.Code, state.Error.Code);
        Assert.Contains("the login shell on box couldn't run", state.Error.Message, StringComparison.Ordinal);
        Assert.Contains("exit 1", state.Error.Message, StringComparison.Ordinal);
        Assert.Contains("Command not found.", state.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("update", state.Error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_sindri_that_answers_json_of_another_shape_is_the_one_case_that_says_update()
    {
        var state = await Shell(new FakeToolRunner(Exited(0, "{\"running\":\"yes\",\"remotePort\":\"a-port\"}\n"))).Status(_box, Token);

        Assert.Equal(SindriErrors.RemoteAnswerUnreadable.Code, state.Error.Code);
        Assert.Contains("a shape this build can't read", state.Error.Message, StringComparison.Ordinal);
        Assert.Contains("update the older Sindri", state.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("a-port", state.Error.Message, StringComparison.Ordinal);
    }
}
