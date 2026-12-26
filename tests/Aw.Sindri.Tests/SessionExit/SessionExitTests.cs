using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.SessionExit;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.SessionReports;

namespace Aw.Sindri.Tests.SessionExit;

/// <summary>'session wrap''s exit call (API spec §8.1): proven by the launch secret, it ends the session with the agent's exit code and deletes the launch's files.</summary>
[Lane(TestLane.Unit)]
public sealed class SessionExitTests
{
    private const string Uuid = "0a1b2c3d-0000-4000-8000-000000000001";
    private readonly SessionHarness _s = new();
    private readonly RecordingUsageSampler _sampler;

    public SessionExitTests()
    {
        _sampler = new(_s);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly Terminal _terminal = new();
    private readonly FakeGraphLaunchRuns _runs = new();

    private SessionExitService Service() => new(_s.Events(), _sampler, _terminal, _runs, TimeProvider.System);

    [Theory]
    [InlineData(1, true, "boom")]
    [InlineData(0, true, null)]
    [InlineData(1, false, null)]   // the Mate, or a session the owner opened: no graph run started it
    public async Task Only_a_failed_workflow_step_leaves_its_terminal_lines_on_session_ended(int code, bool step, string? expected)
    {
        await _s.Started();
        _runs.Record(A.SessionExitRequest().Build().LaunchId, step ? WorkflowRunId.From("nightly@3:12") : null);

        _ = await Service().Handle(A.SessionExitRequest().WithExitCode(code).Build(), Token);

        var recorded = Assert.Single(_s.Views.Slice.Store.Events);
        Assert.Equal(expected, _s.Views.Slice.Events.Payload<SessionEnded>(recorded).Value.Terminal);
    }

    [Fact]
    public async Task A_step_that_exits_before_its_run_is_recorded_still_keeps_its_terminal()
    {
        await _s.Started();
        var late = new LateRuns();
        var service = new SessionExitService(_s.Events(), _sampler, _terminal, late, TimeProvider.System);

        _ = await service.Handle(A.SessionExitRequest().WithExitCode(1).Build(), Token);

        var recorded = Assert.Single(_s.Views.Slice.Store.Events);
        Assert.Equal("boom", _s.Views.Slice.Events.Payload<SessionEnded>(recorded).Value.Terminal);
    }

    private sealed class LateRuns : IGraphLaunchRuns
    {
        public ValueTask<Result<BoardCardId?>> CardOf(Core.Launch.LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<BoardCardId?>(value: null));

        private int _asked;

        public ValueTask<Result<string?>> ConversationOf(Core.Launch.LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult<Result<string?>>((string?)null);

        public ValueTask<Result<WorkflowRunId?>> RunOf(Core.Launch.LaunchId launch, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<WorkflowRunId?>>(_asked++ == 0 ? SindriErrors.LaunchNotFound.With("not yet") : WorkflowRunId.From("nightly@3:12"));
    }

    private sealed class Terminal : ILaunchTerminal
    {
        public ValueTask<string?> Tail(Core.Launch.LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("boom");
    }

    [Fact]
    public async Task SessionExit_records_session_ended_with_the_exit_code()
    {
        await _s.Started();

        var result = await Service().Handle(A.SessionExitRequest().WithExitCode(7).Build(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var recorded = Assert.Single(_s.Views.Slice.Store.Events);
        var payload = _s.Views.Slice.Events.Payload<SessionEnded>(recorded).Value;
        Expect.Equal((EventTypes.SessionEnded, $"session.ended:{A.FirstLaunchId.Value}", A.FirstItemId.Value), (recorded.Envelope.Type, recorded.IdempotencyKey, recorded.Item));
        Expect.Equal((A.FirstLaunchId, SessionEndReason.Exit, 7), (payload.Launch, payload.Reason, payload.ExitCode));
    }

    [Fact]
    public async Task A_wrong_secret_is_SND_AUTH_003_and_records_nothing()
    {
        await _s.Started();

        var result = await Service().Handle(A.SessionExitRequest().WithProof("not-the-proof").Build(), Token);

        Expect.True(result.IsError && string.Equals(result.Error.Code, SindriErrors.AuthLaunchSecret.Code, StringComparison.Ordinal));
        Expect.Equal(0, _s.Views.Slice.Store.Events.Count);
        Expect.Equal(0, _s.Files.Forgotten.Count);
    }

    [Fact]
    public async Task The_reported_id_is_recorded_before_the_end()
    {
        await _s.Started(target: "codex");

        _ = await Service().Handle(A.SessionExitRequest().WithSessionId(Uuid).Build(), Token);

        Assert.Equal([EventTypes.LaunchSessionReported, EventTypes.SessionEnded], _s.Views.Slice.Store.Events.OrderBy(static e => e.Sequence).Select(static e => e.Envelope.Type), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Ending_deletes_the_launchs_files_and_a_late_call_cannot_validate()
    {
        await _s.Started();
        var service = Service();

        _ = await service.Handle(A.SessionExitRequest().Build(), Token);
        var late = await service.Handle(A.SessionExitRequest().Build(), Token);

        Expect.Equal(A.FirstLaunchId, Assert.Single(_s.Files.Forgotten));
        Expect.True(late.IsError && string.Equals(late.Error.Code, SindriErrors.AuthLaunchSecret.Code, StringComparison.Ordinal));
        _ = Assert.Single(_s.Views.Slice.Store.Events);
    }

    [Fact]
    public async Task Ending_forgets_the_silence_clock()
    {
        await _s.Started();
        _s.Liveness.Beat(A.FirstLaunchId, _s.Now);

        _ = await Service().Handle(A.SessionExitRequest().Build(), Token);

        Expect.Equal(0, _s.Liveness.Silent(_s.Now.AddDays(1), LaunchRules.LostAfter).Count);
    }

    [Fact]
    public async Task A_limit_exit_appends_session_ended_limit_with_kind_limit_and_peaks_never_lost()
    {
        await _s.Started();
        var peaks = new LimitPeaks(MemoryBytes: 2_200_000_000, CpuPercent: 80, Tasks: 12, WallSeconds: 300);
        var limit = new LimitEnd(LimitKind.Memory, Limit: 2_000_000_000, Peak: 2_200_000_000, peaks);

        var result = await Service().Handle(A.SessionExitRequest().WithExitCode(137).WithLimit(limit).Build(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var payload = _s.Views.Slice.Events.Payload<SessionEnded>(Assert.Single(_s.Views.Slice.Store.Events)).Value;
        Assert.Equal([(A.FirstLaunchId, 0)], _sampler.Flushed);
        Expect.Equal((SessionEndReason.Limit, LimitKind.Memory, 2_000_000_000L, 2_200_000_000L, peaks, null), (payload.Reason, payload.Kind, payload.Limit, payload.Peak, payload.Peaks, payload.ExitCode));
    }

    [Fact]
    public async Task Every_exit_takes_a_final_usage_sample_before_session_ended()
    {
        await _s.Started();

        _ = await Service().Handle(A.SessionExitRequest().Build(), Token);

        Assert.Equal([(A.FirstLaunchId, 0)], _sampler.Flushed);   // the flush ran while the ledger held no session.ended yet
    }

    [Fact]
    public async Task A_failed_final_sample_still_ends_the_session()
    {
        await _s.Started();
        _sampler.Fail = true;

        var result = await Service().Handle(A.SessionExitRequest().WithExitCode(3).Build(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var payload = _s.Views.Slice.Events.Payload<SessionEnded>(Assert.Single(_s.Views.Slice.Store.Events)).Value;
        Expect.Equal((SessionEndReason.Exit, 3), (payload.Reason, payload.ExitCode));
    }
}
