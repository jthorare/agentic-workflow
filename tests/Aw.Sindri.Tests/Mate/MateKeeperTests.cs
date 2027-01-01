using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>
/// The Mate across a control plane restart (issue 5966): a Mate that ran comes back by itself on its last conversation with a new forwarder and secret,
/// one that ended or that the owner ended stays stopped, and nothing is stopped while the forwarder can't listen.
/// </summary>
public sealed partial class MateKeeperTests : IDisposable
{
    private const string Last = "0a1b2c3d-0000-4000-8000-00000000000a";
    private const string Seen = "0a1b2c3d-0000-4000-8000-00000000000b";
    private static readonly HostRef _session = new(Core.Launch.HostKind.Tmux, "snd-mate");

    private static readonly AgentEntry _claude = new(AgentId.From("claude-code"), Label: "Claude Code", Bin: "claude", ProcessName: "claude", Transcripts: null, Resume: ["{bin}", "--resume", "{sessionId}"]);

    private readonly string _home = Directory.CreateTempSubdirectory("aw-mate-keeper-").FullName;
    private readonly FakeSessionHost _host = new() { AnswersPresence = true };
    private readonly InMemoryMateRecordStore _records = new();
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly MateStarts _starts = new();
    private readonly MateLaunchRegistry _launch;

    public MateKeeperTests()
    {
        _launch = new MateLaunchRegistry(new LauncherOptions(_home));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private static MateRecord Ran(string? conversation = Last) => new(Wanted: true, AgentId.From("claude-code"), conversation is null ? null : SessionId.From(conversation));

    private MateKeeper Keeper(int? port = 4242, IMateRexHost? rex = null)
    {
        var home = new FakeSindriHome(_home);
        var seat = new MateSeat(_host, _host, rex);
        var starter = new MateStarter(new MateFolder(home), _launch, new FixedAgentCatalog(_claude), new FakeEnvironment(), _host, rex);
        var runner = new MateRunner(seat, new FakeMateForwarder(port, _launch), starter, _records, _starts, MateServices.NoAgents()) { Settle = TimeSpan.Zero };
        return new MateKeeper(runner, seat, _records, new MateSight(_snapshot, home, _starts), MateServices.Switcher(runner, _records, _starts));
    }

    // The session a control plane that is gone left behind: it runs, and nothing in this process knows its secret.
    private async Task LeftRunning() =>
        _ = await _host.Start(new HostSession("snd-mate", Path.Combine(_home, "mate"), ["claude"], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(1), Token);

    private void CollectorSees(string conversation, string cwd) => _snapshot.Publish(new SessionSnapshot(
        [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(conversation)), 1, 1, SessionState.Running, StateSource.Record, DateTimeOffset.UnixEpoch) { IdKnown = true, Cwd = cwd }],
        [], [], DateTimeOffset.UnixEpoch));

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_that_ran_before_the_restart_comes_back_on_its_last_conversation_with_a_new_secret()
    {
        await LeftRunning();
        _records.Record = Ran();

        var back = await Keeper().Recover(Token);

        Assert.Equal("running", back.Value?.State);
        Assert.Equal(4242, back.Value?.ForwarderPort);
        Assert.Equal(2, _host.Started.Count);
        string[] expected = ["--resume", Last];
        Assert.Equal(expected, _host.Started[1].Argv.TakeLast(2).ToArray());
        Assert.NotNull(_launch.Current);
        Assert.Equal(Ran() with { ForwarderPort = 4242, Launch = _launch.Current.Launch }, _records.Record);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_conversation_the_collector_sees_in_the_mates_folder_is_the_one_resumed()
    {
        await LeftRunning();
        _records.Record = Ran(conversation: null);
        CollectorSees(Seen, Path.Combine(_home, "mate"));

        _ = await Keeper().Recover(Token);

        string[] expected = ["--resume", Seen];
        Assert.Equal(expected, _host.Started[1].Argv.TakeLast(2).ToArray());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_in_another_folder_is_not_the_mates_conversation()
    {
        await LeftRunning();
        _records.Record = Ran();
        CollectorSees(Seen, Path.Combine(_home, "elsewhere"));

        _ = await Keeper().Recover(Token);

        string[] expected = ["--resume", Last];
        Assert.Equal(expected, _host.Started[1].Argv.TakeLast(2).ToArray());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_opened_in_the_mates_folder_on_another_tmux_session_is_not_the_mates_conversation()
    {
        await LeftRunning();
        _records.Record = Ran();
        var other = new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(Seen)), 1, 1, SessionState.Running, StateSource.Record, DateTimeOffset.UnixEpoch)
        {
            IdKnown = true,
            Cwd = Path.Combine(_home, "mate"),
            Host = new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts(Socket: null, "sindri", "work-1", Pane: null) },
        };
        _snapshot.Publish(new SessionSnapshot([other], [], [], DateTimeOffset.UnixEpoch));

        _ = await Keeper().Recover(Token);

        string[] expected = ["--resume", Last];
        Assert.Equal(expected, _host.Started[1].Argv.TakeLast(2).ToArray());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_record_that_cannot_be_read_is_reported_and_nothing_is_started_or_stopped()
    {
        await LeftRunning();
        _records.LoadFails = SindriErrors.MateStartFailed.With("the Mate's record can't be read: bad json");

        var back = await Keeper().Recover(Token);

        Assert.Equal("SND-MATE-002", back.Error.Code);
        _ = Assert.Single(_host.Started);
        Assert.True(await _host.Exists(_session, Token));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_look_that_tmux_does_not_answer_keeps_the_mate_wanted()
    {
        await LeftRunning();
        _records.Record = Ran();
        _host.ExistsAnswersFalse = true;   // 'has-session' passed its budget: Exists says false and Presence says nothing

        _ = await Keeper().Observe(Token);

        Assert.Equal(0, _records.Saves);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_first_restart_after_the_upgrade_keeps_the_record_while_tmux_does_not_answer()
    {
        await LeftRunning();
        _records.Record = new MateRecord(Wanted: true);   // a home from before the record: no agent
        _host.ExistsAnswersFalse = true;

        var back = await Keeper().Recover(Token);

        Assert.Equal("SND-MATE-008", back.Error.Code);
        Assert.Equal(0, _records.Saves);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_with_no_session_left_comes_back_when_a_start_recorded_it()
    {
        _records.Record = Ran();   // the computer restarted: tmux is gone too

        var back = await Keeper().Recover(Token);

        Assert.Equal("running", back.Value?.State);
        Assert.Contains("--resume", Assert.Single(_host.Started).Argv, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_whose_agent_ended_stays_stopped_and_keeps_its_last_output()
    {
        await LeftRunning();
        _host.End("snd-mate");
        _records.Record = Ran();

        var back = await Keeper().Recover(Token);

        Assert.False(back.IsError);
        Assert.Null(back.Value);
        _ = Assert.Single(_host.Started);
        Assert.True(await _host.Exists(_session, Token));
        Assert.False(_records.Record?.Wanted);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pane_timeout_preserves_an_ended_mate_until_tmux_can_confirm_it_ended()
    {
        await LeftRunning();
        _host.End("snd-mate");
        _host.PaneLookupFails = true;
        _records.Record = Ran();
        var keeper = Keeper();

        var first = await keeper.Recover(Token);

        Assert.Equal(SindriErrors.MateStandingUnknown.Code, first.Error.Code);
        Assert.Equal(Ran(), _records.Record);
        Assert.True(await _host.Exists(_session, Token));

        _host.PaneLookupFails = false;
        var retry = await keeper.Recover(Token);

        Assert.Null(retry.Value);
        Assert.False(_records.Record?.Wanted);
        _ = Assert.Single(_host.Started);
        Assert.True(await _host.Exists(_session, Token));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Recovery_and_observation_report_a_write_failure_when_the_agent_ended()
    {
        await LeftRunning();
        _host.End("snd-mate");
        _records.Record = Ran();
        _records.SaveFails = SindriErrors.MateStartFailed.With("disk full");
        var keeper = Keeper();

        var recovered = await keeper.Recover(Token);
        var observed = await keeper.Observe(Token);

        Assert.Equal(_records.SaveFails, recovered.Error);
        Assert.Equal(_records.SaveFails, observed.Error);
        Assert.Equal(Ran(), _records.Record);
        _ = Assert.Single(_host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_that_was_not_wanted_is_not_started()
    {
        _records.Record = Ran() with { Wanted = false };

        var back = await Keeper().Recover(Token);

        Assert.Null(back.Value);
        Assert.Empty(_host.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_home_whose_mate_is_older_than_the_record_and_no_longer_runs_starts_nothing()
    {
        _records.Record = new MateRecord(Wanted: true);

        var back = await Keeper().Recover(Token);

        Assert.Null(back.Value);
        Assert.Empty(_host.Started);
        Assert.False(_records.Record?.Wanted);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_mate_this_control_plane_started_is_left_alone_so_a_second_recover_starts_nothing()
    {
        await LeftRunning();
        _records.Record = Ran();
        var keeper = Keeper();
        _ = await keeper.Recover(Token);

        var again = await keeper.Recover(Token);

        Assert.Null(again.Value);
        Assert.Equal(2, _host.Started.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task While_the_forwarder_cannot_listen_the_session_that_runs_is_not_stopped()
    {
        await LeftRunning();
        _records.Record = Ran();

        var back = await Keeper(port: null).Recover(Token);

        Assert.Equal("SND-MATE-003", back.Error.Code);
        _ = Assert.Single(_host.Started);
        Assert.True(await _host.Exists(_session, Token));
        Assert.Equal(Ran(), _records.Record);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(Last)]
    [InlineData(null)]
    public async Task A_recovery_starts_nothing_and_keeps_the_record_while_rex_does_not_answer(string? conversation)
    {
        var recorded = conversation is null ? new MateRecord(Wanted: true) : Ran(conversation);
        _records.Record = recorded;

        var back = await Keeper(rex: new QuietRex(presence: null)).Recover(Token);

        Assert.Equal(SindriErrors.MateStandingUnknown.Code, back.Error.Code);
        Assert.Empty(_host.Started);
        Assert.Equal(recorded, _records.Record);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_look_keeps_the_mate_wanted_while_rex_does_not_answer()
    {
        _records.Record = Ran();

        _ = await Keeper(rex: new QuietRex(presence: null)).Observe(Token);

        Assert.Equal(Ran(), _records.Record);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_look_records_the_conversation_the_collector_sees()
    {
        await LeftRunning();
        _records.Record = Ran(conversation: null);
        CollectorSees(Seen, Path.Combine(_home, "mate") + "/");

        _ = await Keeper().Observe(Token);

        Assert.Equal(Ran(Seen), _records.Record);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_look_does_not_save_a_conversation_from_a_pass_before_the_last_start()
    {
        await LeftRunning();
        _records.Record = Ran();
        CollectorSees(Seen, Path.Combine(_home, "mate"));   // the pass ran at the epoch
        _starts.Last = DateTimeOffset.UnixEpoch.AddSeconds(1);

        _ = await Keeper().Observe(Token);

        Assert.Equal(Ran(), _records.Record);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("SND-MATE-003", true)]
    [InlineData("SND-MATE-008", true)]
    [InlineData("SND-MATE-002", false)]
    public void Only_a_forwarder_or_a_host_that_does_not_answer_yet_is_tried_again(string code, bool again) => Assert.Equal(again, MateHost.TriesAgain(code));

    [Fact, Trait("Lane", "unit")]
    public async Task A_look_at_a_mate_whose_agent_ended_records_that_it_is_not_wanted()
    {
        await LeftRunning();
        _host.End("snd-mate");
        _records.Record = Ran();

        _ = await Keeper().Observe(Token);

        Assert.Equal(Ran() with { Wanted = false }, _records.Record);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_look_at_a_running_mate_the_collector_has_not_seen_changes_nothing()
    {
        await LeftRunning();
        _records.Record = Ran();

        _ = await Keeper().Observe(Token);

        Assert.Equal(0, _records.Saves);
        _ = Assert.Single(_host.Started);
    }
}
