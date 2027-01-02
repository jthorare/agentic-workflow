using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Server;

/// <summary>The watch over the Temporal dev server, on a fake clock (issue 7652).</summary>
public sealed class TemporalWatchTests : IDisposable
{
    private const int Serve = 42;
    private readonly FakeTimeProvider _clock = new();
    private readonly FakeTemporalServer _server = new();
    private readonly InMemoryEndpointFile _file = new();
    private readonly HeldLease _held = new();
    private readonly ListLogger<TemporalWatch> _log = new();
    private readonly CountingWorker _worker = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly EndpointRecord _record;

    public TemporalWatchTests()
    {
        _record = new EndpointRecord(_file);
    }

    public void Dispose()
    {
        _record.Dispose();
        _stop.Dispose();
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_server_that_dies_is_replaced_and_the_worker_moves_to_the_new_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var (first, run) = await Start(ct);

        _server.Die();
        await Until(() => _server.Starts == 2 && _worker.Polled.Count == 2, ct);

        Assert.Equal([first, _server.Running!], _worker.Polled);   // why: the second start set it
        Assert.Equal(1, _worker.MostAtOnce);
        Assert.Equal(_server.Running, (await _file.Read(ct)).Value?.Temporal);
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task While_the_server_is_down_no_worker_polls_and_control_json_names_no_server()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);
        _server.StartFailure = FakeTemporalServer.MissingBinary();

        _server.Die();
        await Until(() => _server.Refused >= 2 && _worker.Running == 0, ct);

        Assert.Equal((0, 1), (_worker.Running, _worker.Polled.Count));
        Assert.Null((await _file.Read(ct)).Value?.Temporal);   // why: TemporalFrontend refuses at once on a record without a server
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_server_that_does_not_come_back_is_tried_less_and_less_often_and_warned_about_twice()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);
        _server.StartFailure = FakeTemporalServer.MissingBinary();

        _server.Die();
        var from = _clock.GetUtcNow();
        await Until(() => _clock.GetUtcNow() - from >= TimeSpan.FromMinutes(10) && _server.Refused >= 10, ct);

        Assert.InRange(_server.Refused, 10, 16);   // why: 1+2+4+8+16+32 s, then one a minute
        Assert.Equal(2, _log.Lines.Count);         // why: the outage and the first reason; ten minutes must not fill serve.log
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_server_that_dies_right_after_each_start_waits_longer_each_time()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);
        _server.DiesAtOnce = true;

        _server.Die();
        var from = _clock.GetUtcNow();
        await Until(() => _clock.GetUtcNow() - from >= TimeSpan.FromMinutes(10) && _server.Starts >= 10, ct);

        Assert.InRange(_server.Starts, 10, 17);
        _ = Assert.Single(_log.Lines, static l => l.Contains("starting it again", StringComparison.Ordinal));
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_worker_that_ends_by_itself_runs_again_on_the_server_that_still_answers()
    {
        var ct = TestContext.Current.CancellationToken;
        var (first, run) = await Start(ct);

        _worker.EndByItself();
        await Until(() => _worker.Polled.Count == 2, ct);

        Assert.Equal([first, first], _worker.Polled);
        Assert.Equal((1, 1), (_server.Starts, _server.Ensures));   // why: an Ensure would probe, and kill, a server that only answers slowly
        Assert.Equal(first, (await _file.Read(ct)).Value?.Temporal);
        Assert.Contains(_log.Lines, static l => l.Contains("worker runs again", StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Lines, static l => l.Contains("server runs again", StringComparison.Ordinal));
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task An_outage_warns_once_about_the_worker_and_once_about_the_server()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);

        _worker.EndByItself();
        await Until(() => _worker.Polled.Count == 2, ct);
        _server.Die();
        _worker.EndByItself();   // wakes the watch without the clock, so the death stays within the minute on any runner
        await Until(() => _server.Starts == 2 && _worker.Polled.Count == 3, ct);
        _worker.EndByItself();
        await Until(() => _worker.Polled.Count == 4, ct);
        _server.Die();
        _worker.EndByItself();
        await Until(() => _server.Starts == 3 && _worker.Polled.Count == 5, ct);

        _ = Assert.Single(_log.Lines, static l => l.Contains("The Temporal server", StringComparison.Ordinal));
        _ = Assert.Single(_log.Lines, static l => l.Contains("The Temporal worker stopped", StringComparison.Ordinal));
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task No_server_starts_while_the_lease_is_paused()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);
        var grant = new LeaseGrant(new FakeProcessProbe().Self(), 1, _clock.GetUtcNow());
        _held.Hold(grant);
        Assert.True(_held.PauseWrites(grant, _clock.GetUtcNow()));

        _server.Die();
        var from = _clock.GetUtcNow();
        await Until(() => _clock.GetUtcNow() - from >= TimeSpan.FromMinutes(2) && _log.Lines.Count > 0, ct);
        var paused = _server.Starts;
        Assert.True(_held.ResumeWrites(grant with { Epoch = 2 }, _clock.GetUtcNow()));
        await Until(() => _server.Starts == 2, ct);

        Assert.Equal(1, paused);
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_stop_ends_the_wait_for_the_next_start_and_starts_no_server()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);
        _server.StartFailure = FakeTemporalServer.MissingBinary();
        _server.Die();
        await Until(() => _server.Refused >= 3, ct);
        var refused = _server.Refused;

        await Stop(run, ct);

        Assert.Equal(refused, _server.Refused);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_slow_drain_blocks_no_restart_and_starts_no_second_worker()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);
        _worker.HoldStops();
        _server.StartFailure = FakeTemporalServer.MissingBinary();

        _server.Die();
        await Until(() => _server.Refused >= 1, ct);
        Assert.Null((await _file.Read(ct)).Value?.Temporal);
        Assert.Equal(1, _worker.Running);
        _server.StartFailure = null;
        await Until(() => Logged("server runs again") && Logged("has not stopped"), ct);

        Assert.Equal(_server.Running, (await _file.Read(ct)).Value?.Temporal);
        Assert.Equal((2, 1, 1), (_server.Starts, _worker.Running, _worker.Polled.Count));
        _worker.ReleaseStops();
        await Until(() => _worker.Polled.Count == 2, ct);
        Assert.Equal(_server.Running, _worker.Polled[1]);
        Assert.Equal((1, 1), (_worker.Running, _worker.MostAtOnce));
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_drain_longer_than_a_minute_does_not_count_as_time_the_server_was_up()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);
        _worker.HoldStops();
        _server.DiesAtOnce = true;

        _server.Die();
        var from = _clock.GetUtcNow();
        await Until(() => _clock.GetUtcNow() - from >= TimeSpan.FromMinutes(3) && _server.Starts >= 5, ct);
        _worker.ReleaseStops();
        await Until(() => _clock.GetUtcNow() - from >= TimeSpan.FromMinutes(6) && _server.Starts >= 8, ct);

        Assert.InRange(_server.Starts, 8, 13);   // why: 1+2+4+8+16+32 s, then one a minute
        _ = Assert.Single(_log.Lines, static l => l.Contains("starting it again", StringComparison.Ordinal));
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_look_that_throws_is_logged_and_the_watch_goes_on()
    {
        var ct = TestContext.Current.CancellationToken;
        var (first, run) = await Start(ct);

        _server.ListenFailure = new InvalidOperationException("the look broke");
        await Until(() => _worker.Polled.Count == 2, ct);

        Assert.Equal([first, first], _worker.Polled);
        Assert.Equal(1, _worker.MostAtOnce);
        Assert.Contains("the look broke", Assert.Single(_log.Lines), StringComparison.Ordinal);
        _server.Die();
        await Until(() => _server.Starts == 2 && _worker.Polled.Count == 3, ct);
        await Stop(run, ct);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "unit")]
    public async Task A_stop_during_a_drain_ends_the_watch_only_once_the_worker_has_stopped()
    {
        var ct = TestContext.Current.CancellationToken;
        var (_, run) = await Start(ct);
        _worker.HoldStops();
        _server.StartFailure = FakeTemporalServer.MissingBinary();
        _server.Die();
        await Until(() => _server.Refused >= 1, ct);

        await _stop.CancelAsync();
        await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, ct);
        var ended = run.IsCompleted;
        _worker.ReleaseStops();

        await Stop(run, ct);
        Assert.False(ended);
    }

    private bool Logged(string part) => _log.Lines.Any(l => l.Contains(part, StringComparison.Ordinal));

    private async Task<(TemporalEndpoint First, Task Run)> Start(CancellationToken ct)
    {
        var first = (await _server.Ensure(ct)).Value;
        _ = await _file.Write(new ControlEndpoint(new Uri("http://127.0.0.1:1"), Serve, 1) { Temporal = first }, ct);
        var run = new TemporalWatch(_server, _worker, _record, _held, _clock, _log).Run(first, Serve, _stop.Token);
        return (first, run);
    }

    private async Task Stop(Task run, CancellationToken ct)
    {
        await _stop.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, ct);
        Assert.Equal(0, _worker.Running);
    }

    /// <summary>Moves the clock a second at a time until <paramref name="met"/>, letting the watch run between two steps.</summary>
    private async Task Until(Func<bool> met, CancellationToken ct)
    {
        while (!met())
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(2), TimeProvider.System, ct);
        }
    }
}
