using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>
/// One round of re-reads (#2775): it waits <see cref="HealthViewModel.RoundWait"/> for its reads and no longer, a view still reading is left alone by the next
/// round and reads once more when its answer is in, and the slow background reads take turns, two at a time.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RefreshRoundTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private HealthViewModel Health() => new(new InMemoryEndpointRecords(), _server, _clock, new FakeClipboard());

    private static async Task Until(Func<bool> done)
    {
        while (!done())
        {
            Token.ThrowIfCancellationRequested();
            await Task.Yield();
        }
    }

    [Fact]
    public Task A_read_that_is_still_running_after_the_round_wait_does_not_hold_the_round() => UiThread.Run(async () =>
    {
        var health = Health();
        var stuck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        health.Follow(async (_, token) => await stuck.Task.WaitAsync(token));

        var round = health.RefreshViews(_api, Token);
        Assert.False(round.IsCompleted);   // inside the wait, the round still waits for every read
        _clock.Advance(HealthViewModel.RoundWait);
        await round;

        Assert.Equal(1, health.ViewReads);
        stuck.SetResult();
    }, Token);

    [Fact]
    public Task The_next_round_reads_the_other_views_and_the_one_still_reading_reads_once_more_when_its_answer_is_in() => UiThread.Run(async () =>
    {
        var health = Health();
        var gates = new List<TaskCompletionSource>();
        var quick = 0;
        health.Follow(async (_, token) =>
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            gates.Add(gate);
            await gate.Task.WaitAsync(token);
        });
        health.Follow((_, _) =>
        {
            quick++;
            return Task.CompletedTask;
        });
        var first = health.RefreshViews(_api, Token);
        _clock.Advance(HealthViewModel.RoundWait);
        await first;

        await health.RefreshViews(_api, Token);   // the slow view is still reading: this round does not wait for it and does not start it a second time

        Assert.Equal((1, 2, 2), (gates.Count, quick, health.ViewReads));
        gates[0].SetResult();
        await Until(() => gates.Count == 2);   // the second round's event is not lost: the view reads again once its first answer is in
        gates[1].SetResult();
        var third = health.RefreshViews(_api, Token);
        await Until(() => gates.Count == 3);   // read by this round, or right after the second answer when the round found it still reading
        gates[2].SetResult();
        await third;
        Assert.Equal(3, quick);
    }, Token);

    [Fact]
    public Task Background_reads_take_turns_two_at_a_time() => UiThread.Run(async () =>
    {
        var health = Health();
        TaskCompletionSource[] gates = [new(TaskCreationOptions.RunContinuationsAsynchronously), new(TaskCreationOptions.RunContinuationsAsynchronously), new(TaskCreationOptions.RunContinuationsAsynchronously)];
        var started = 0;
        Task<bool> Read(int i) => health.InTurn(async () =>
        {
            started++;
            await gates[i].Task.WaitAsync(Token);
            return true;
        });

        Task<bool>[] reads = [Read(0), Read(1), Read(2)];
        Assert.Equal(2, started);

        gates[0].SetResult();
        Assert.True(await reads[0]);
        await Until(() => started == 3);   // the third read took the turn the first one gave up
        gates[1].SetResult();
        gates[2].SetResult();
        var answers = await Task.WhenAll(reads);
        Assert.Equal([true, true, true], answers);
    }, Token);
}
