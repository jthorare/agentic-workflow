using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.SweepLostSessions;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the idle sweep is told about a session's card messages (issue 6030): one kept for that agent counts until it has arrived, one for another agent never does.</summary>
[Lane(TestLane.Integration)]
public sealed class CardWakeMessagesTests : IDisposable
{
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly LaunchId _other = LaunchId.From("LCH-00000000000000000000000000000002");
    private readonly TempHome _home = new();
    private readonly LedgerDatabase _database;
    private readonly SqliteCardWakes _queue;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly CardWakeTurns _turns;

    public CardWakeMessagesTests()
    {
        _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), new FakeTimeProvider(KnownInstants.Epoch));
        _queue = new SqliteCardWakes(_database);
        _turns = new CardWakeTurns(_clock);
    }

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_message_kept_for_an_agent_waits_for_it_until_it_has_arrived()
    {
        var messages = new CardWakeMessages(_queue, _turns);
        Assert.False(await messages.Waiting(A.FirstLaunchId, Token));

        _ = await _queue.Add(new NewCardWake(_card, "r1", "h", "{}", "owner") { Launch = A.FirstLaunchId.Value }, Token);
        Assert.True(await messages.Waiting(A.FirstLaunchId, Token));
        Assert.False(await messages.Waiting(_other, Token));

        Assert.NotNull((await _queue.Take(_card, ownerOnly: false, Token)).Value);
        Assert.True(await messages.Waiting(A.FirstLaunchId, Token));   // being sent

        _ = await _queue.Settle("r1", proven: true, Token);
        Assert.False(await messages.Waiting(A.FirstLaunchId, Token));
    }

    [Fact]
    public async Task A_message_being_sent_to_a_session_not_written_down_yet_counts_for_every_agent()
    {
        var messages = new CardWakeMessages(_queue, _turns);
        _ = await _queue.Add(new NewCardWake(_card, "r1", "h", "{}", "timer"), Token);
        Assert.False(await messages.Waiting(A.FirstLaunchId, Token));   // the known limit: a waiting message that names no agent

        Assert.NotNull((await _queue.Take(_card, ownerOnly: false, Token)).Value);
        Assert.True(await messages.Waiting(A.FirstLaunchId, Token));

        _ = await _queue.Aim("r1", _other.Value, Token);
        Assert.False(await messages.Waiting(A.FirstLaunchId, Token));
        Assert.True(await messages.Waiting(_other, Token));
    }

    [Fact]
    public async Task A_queue_that_cannot_be_read_counts_as_a_waiting_message()
    {
        var messages = new CardWakeMessages(new NoWakes { Unreadable = SindriErrors.ViewsStalled.With("The ledger is busy") }, _turns);

        Assert.True(await messages.Waiting(A.FirstLaunchId, Token));
        Assert.False(await new CardWakeMessages(new NoWakes(), _turns).Waiting(A.FirstLaunchId, Token));
    }

    [Fact]
    public void The_time_of_a_typed_message_is_the_delivery_s()
    {
        _turns.Sent(A.FirstLaunchId, KnownInstants.Epoch, KnownInstants.Epoch.AddSeconds(5));

        Expect.Equal(KnownInstants.Epoch.AddSeconds(5), new CardWakeMessages(_queue, _turns).DeliveredAt(A.FirstLaunchId));
    }

    [Fact]
    public void A_message_typed_in_just_before_a_restart_does_not_get_its_agent_ended_right_after_the_start()
    {
        var turnEnded = _clock.GetUtcNow();
        _clock.Advance(TimeSpan.FromSeconds(115));
        _turns.Sent(A.FirstLaunchId, turnEnded, _clock.GetUtcNow());
        _clock.Advance(TimeSpan.FromSeconds(10));
        var restarted = new CardWakeMessages(_queue, new CardWakeTurns(_clock));   // a new process remembers no message

        IdleAction Next(int seconds)
        {
            _clock.Advance(TimeSpan.FromSeconds(seconds));
            return IdleRules.Decide(new IdleInputs(_clock.GetUtcNow(), turnEnded, TurnFailed: null, SnapshotIdleSince: null, ToolRunning: false, Nudged: null) { Delivered = restarted.DeliveredAt(A.FirstLaunchId) }, LaunchRules.StalledAfter);
        }

        Expect.Equal(IdleAction.None, Next(1));
        Expect.Equal(IdleAction.None, Next(118));
        Expect.Equal(IdleAction.End, Next(1));   // one that is really idle still goes, the idle time after the start
    }
}
