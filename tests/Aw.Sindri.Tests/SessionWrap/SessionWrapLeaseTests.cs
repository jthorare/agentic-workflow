using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Host.Commands.SessionWrap;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.SessionWrap;

/// <summary>A wrap whose control plane stops answering ends its agent after the lease and writes down why, so no agent runs for long with nobody watching it.</summary>
[Lane(TestLane.Integration)]
public sealed class SessionWrapLeaseTests : IDisposable
{
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(20);
    private readonly TimerSteppingClock _clock = new(KnownInstants.Epoch);
    private readonly FakeChildren _children = new();
    private readonly StringWriter _errors = new();
    private readonly TempHome _home = new();
    private readonly GoneTerminal _gone = new();
    private readonly FakeWrapCalls _calls;

    public SessionWrapLeaseTests()
    {
        _calls = new FakeWrapCalls(_clock);
    }

    public void Dispose()
    {
        _errors.Dispose();
        _gone.Dispose();
        _home.Dispose();
    }

    private string EndFile => LaunchEndFile.PathFor(_home.Path, A.FirstLaunchId);

    // Where a wrap notes what it can't tell the control plane, beside the other files of the launch
    private string NotesFile => Path.Combine(_home.Path, "launch", "wraps", $"{A.FirstLaunchId.Value}.log");

    private async Task<string> Notes() => File.Exists(NotesFile) ? await File.ReadAllTextAsync(NotesFile, TestContext.Current.CancellationToken) : string.Empty;

    private Task<int> Start(TextWriter? errors = null, bool confined = false, string? sindriHome = null)
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal) { ["PATH"] = "/usr/bin:/bin", ["AW_SINDRI_LAUNCH_SECRET"] = "wrap-proof" };
        var command = new SessionWrapCommand(_calls, _children, name => env.GetValueOrDefault(name), _clock, errors ?? _errors, new FakeIds(), new WrapExtras(SindriHome: sindriHome ?? _home.Path, Confined: confined));
        return command.Run(["--launch", A.FirstLaunchId.Value, "--", "/bin/sh", "-c", "agent"], TestContext.Current.CancellationToken);
    }

    private Task Pass(TimeSpan span) => _clock.RunFor(span, TestContext.Current.CancellationToken);

    private static Task<int> Ended(Task<int> run) => run.WaitAsync(_deadline, TimeProvider.System, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Wrap_ends_the_agent_after_the_lease()
    {
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        var run = Start();

        await Pass(TimeSpan.FromMinutes(29));
        Expect.True(!_children.Child!.Killed && !File.Exists(EndFile));
        await Pass(TimeSpan.FromMinutes(1.5));

        Expect.Equal(137, await Ended(run));
        Expect.True(_children.Child.Killed);
        Expect.Equal("unsupervised", await File.ReadAllTextAsync(EndFile, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_heartbeat_that_never_returns_is_not_an_answer()
    {
        _calls.HangOnBeat = true;
        var run = Start();

        // why: a hung beat and the pause after it each arm this timer; stepping second by second runs ahead of a busy computer and ends before the lease does
        var stepping = _clock.RunUntil(run, LaunchRules.HeartbeatEvery, TimeSpan.FromMinutes(32), TestContext.Current.CancellationToken);

        Expect.Equal(137, await Ended(run));   // its real deadline also ends a run where no such timer is ever armed
        await stepping;
        Expect.True(File.Exists(EndFile));
    }

    [Fact]
    public async Task A_terminal_that_is_gone_does_not_keep_the_agent_alive()
    {
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        var run = Start(_gone);

        await Pass(TimeSpan.FromMinutes(32));

        Expect.Equal(137, await Ended(run));
        Expect.True(_children.Child!.Killed && File.Exists(EndFile));
    }

    // why: the agent draws its whole screen on that terminal, and a stop that leaves agents running is a normal event (issue 6707)
    [Fact]
    public async Task While_no_Sindri_answers_the_terminal_of_the_agent_stays_clean_and_the_refusal_is_noted_once()
    {
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        var run = Start();

        await Pass(TimeSpan.FromMinutes(5));
        var seen = _errors.ToString();
        _calls.Refuse = null;   // the exit report would retry on the fake clock, which nobody moves any more
        _children.Child!.Exit(0);
        _ = await Ended(run);

        Expect.Equal(string.Empty, seen);
        var notes = await Notes();
        Expect.Equal(2, notes.Split("heartbeat refused: ").Length);
        Assert.Contains("the control plane went away", notes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_absence_is_noted_again()
    {
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        var run = Start();
        await Pass(TimeSpan.FromMinutes(2));
        _calls.Refuse = null;
        await Pass(TimeSpan.FromMinutes(2));
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        await Pass(TimeSpan.FromMinutes(2));

        _calls.Refuse = null;
        _children.Child!.Exit(0);
        _ = await Ended(run);

        Expect.Equal(3, (await Notes()).Split("heartbeat refused: ").Length);
    }

    [Fact]
    public async Task A_heartbeat_that_throws_is_noted_and_not_written_to_the_terminal()
    {
        _calls.ThrowOnBeat = new UnauthorizedAccessException("the control file is unreadable");
        var run = Start();

        await Pass(TimeSpan.FromMinutes(1));
        _children.Child!.Exit(0);
        _ = await Ended(run);

        Expect.Equal(string.Empty, _errors.ToString());
        Assert.Contains("heartbeat failed: the control file is unreadable", await Notes(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Notes_that_cannot_be_written_stop_neither_the_agent_nor_the_lease()
    {
        await File.WriteAllTextAsync(Path.Combine(_home.Path, "launch"), "a file where the folder belongs", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_home.Path, LaunchFiles.Directory), "a file where the fallback folder belongs", TestContext.Current.CancellationToken);
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        var run = Start();

        await Pass(TimeSpan.FromMinutes(29));
        Expect.True(!_children.Child!.Killed && _errors.ToString().Length == 0);
        await Pass(TimeSpan.FromMinutes(1.5));

        Expect.Equal(137, await Ended(run));
        Assert.Contains("no Sindri answered for 30 minutes: the agent is ended", _errors.ToString(), StringComparison.Ordinal);
    }

    // why: a sandboxed wrap's home is a read-only session home; only its 'launches' link takes a write
    [Fact]
    public async Task A_note_goes_beside_the_launches_files_when_the_home_takes_no_folder()
    {
        await File.WriteAllTextAsync(Path.Combine(_home.Path, "launch"), "a file where the folder belongs", TestContext.Current.CancellationToken);
        var launches = Directory.CreateDirectory(Path.Combine(_home.Path, LaunchFiles.Directory));
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        var run = Start();

        await Pass(TimeSpan.FromMinutes(29));

        var note = await File.ReadAllTextAsync(Path.Combine(launches.FullName, LaunchFiles.WrapLogName(A.FirstLaunchId)), TestContext.Current.CancellationToken);
        Assert.Contains("the control plane went away", note, StringComparison.Ordinal);
        Assert.Equal(string.Empty, _errors.ToString(), StringComparer.Ordinal);   // nothing on the agent's terminal
        await Pass(TimeSpan.FromMinutes(1.5));
        _ = await Ended(run);
    }

    // why: mirrors SessionHome.Create + PlanMounts.AddSindriHome: a 0500 session home whose 'launches' symlink points to the real writable launches folder
    [Fact]
    public async Task A_sandboxed_wrap_with_a_read_only_session_home_writes_through_the_launches_link()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var realLaunches = Directory.CreateDirectory(Path.Combine(_home.Path, LaunchFiles.Directory));
        var sessionHome = Directory.CreateDirectory(Path.Combine(_home.Path, "session-home")).FullName;
        _ = Directory.CreateSymbolicLink(Path.Combine(sessionHome, LaunchFiles.Directory), realLaunches.FullName);
        var writable = File.GetUnixFileMode(sessionHome);
        File.SetUnixFileMode(sessionHome, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
            var run = Start(confined: true, sindriHome: sessionHome);

            await Pass(TimeSpan.FromMinutes(1));
            _calls.Refuse = null;
            _children.Child!.Exit(0);
            Expect.Equal(0, await Ended(run));

            var note = await File.ReadAllTextAsync(Path.Combine(realLaunches.FullName, LaunchFiles.WrapLogName(A.FirstLaunchId)), TestContext.Current.CancellationToken);
            Assert.Contains("the control plane went away", note, StringComparison.Ordinal);
            Expect.Equal(string.Empty, _errors.ToString());
        }
        finally
        {
            File.SetUnixFileMode(sessionHome, writable);
        }
    }

    // why: after a pause of over 120 s serve has recorded the session lost and refuses every beat, but it runs and the agent works
    [Fact]
    public async Task A_refusal_from_a_control_plane_that_answers_is_contact()
    {
        _calls.Refuse = SindriErrors.NotRunning.With("the launch secret is not valid");
        _calls.ServeUp = true;
        var run = Start();

        await Pass(TimeSpan.FromMinutes(32));

        Expect.True(!_children.Child!.Killed);
        _calls.Refuse = null;
        _children.Child.Exit(0);
        Expect.Equal(0, await Ended(run));
    }

    // why: a sandboxed wrap holds a copy of the control record, so it never finds a restarted control plane
    [Fact]
    public async Task A_confined_session_has_no_lease()
    {
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        var run = Start(confined: true);

        await Pass(TimeSpan.FromMinutes(32));

        Expect.True(!_children.Child!.Killed && _calls.Pings == 0);   // a ping against its stale record would only lose the control plane it has
        _calls.Refuse = null;
        _children.Child.Exit(0);
        Expect.Equal(0, await Ended(run));
    }

    // why: serve counts such a beat (SND-LAUNCH-030 says only that the id pattern timed out), and wrap carries the id on every later one
    [Fact]
    public async Task A_refused_session_id_is_still_an_answer()
    {
        _calls.Refuse = SindriErrors.LaunchSessionIdTimedOut.With("the pattern timed out");
        var run = Start();

        await Pass(TimeSpan.FromMinutes(32));

        Expect.True(!_children.Child!.Killed);
        _calls.Refuse = null;
        _children.Child.Exit(0);
        Expect.Equal(0, await Ended(run));
        Expect.True(!File.Exists(EndFile));
    }

    private sealed class GoneTerminal : StringWriter
    {
        public override Task WriteLineAsync(string? value) => Task.FromException(new IOException("the terminal is gone"));
    }

    [Fact]
    public async Task An_agent_that_ended_with_no_Sindri_there_is_written_down_as_exited_while_its_wrap_waits()
    {
        _calls.Refuse = SindriErrors.NotRunning.With("the control plane went away");
        var run = Start();
        await Pass(TimeSpan.FromSeconds(1));
        _children.Child!.Exit(0);

        await Pass(TimeSpan.FromMinutes(1));
        var waiting = !run.IsCompleted;
        var written = File.Exists(EndFile) ? await File.ReadAllTextAsync(EndFile, TestContext.Current.CancellationToken) : null;
        _calls.Refuse = null;
        _calls.ServeUp = true;
        var finishing = Pass(TimeSpan.FromSeconds(30));
        _ = await Ended(run);
        await finishing;

        Expect.True(waiting);
        Expect.Equal(LaunchEndFile.Exited, written);   // before the wait, so the next Sindri types no card message into this session
    }
}
