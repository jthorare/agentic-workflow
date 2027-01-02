using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;
using Xunit;

namespace Aw.Sindri.Testing.Billing;

/// <summary>What every <see cref="IExtraUsageStore"/> does: one ask per launch and UTC day, a pause on time-out, and an answer that stands until the next day.</summary>
public abstract class ExtraUsageStoreContract
{
    private static readonly LaunchId _first = A.FirstLaunchId;
    private static readonly LaunchId _second = LaunchId.From("LCH-000000000000000000000000000000aa");
    private static readonly DateTimeOffset _noon = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A fresh, empty store.</summary>
    /// <returns>The store.</returns>
    protected abstract Task<IExtraUsageStore> Create();

    [Fact]
    public async Task A_refused_launch_asks_once_and_the_oldest_ask_is_first()
    {
        var store = await Create();
        _ = await store.RefusedAsync(_first, 100, _noon, Token);
        _ = await store.RefusedAsync(_second, 200, _noon.AddSeconds(1), Token);

        var again = await store.RefusedAsync(_first, 300, _noon.AddSeconds(2), Token);

        Expect.Equal(_noon, again.Value.AskedAt);
        var asks = (await store.ListAsync(_noon.AddSeconds(3), Token)).Value;
        Expect.Equal(2, asks.Count);
        Expect.Equal((_first, 300L, ExtraUsageState.Asking), (asks[0].Launch, asks[0].NeededMicroUsd, asks[0].State));
        Expect.Equal((_second, 200L, ExtraUsageState.Asking), (asks[1].Launch, asks[1].NeededMicroUsd, asks[1].State));
    }

    [Fact]
    public async Task An_ask_is_unanswered_after_five_minutes_and_a_new_refusal_does_not_reopen_it()
    {
        var store = await Create();
        _ = await store.RefusedAsync(_first, 100, _noon, Token);

        Expect.Equal(ExtraUsageState.Asking, (await store.ListAsync(_noon.AddSeconds(299), Token)).Value.Single().State);
        _ = await store.RefusedAsync(_first, 100, _noon.AddMinutes(5), Token);

        Expect.Equal(ExtraUsageState.Unanswered, (await store.ListAsync(_noon.AddMinutes(5), Token)).Value.Single().State);
    }

    [Theory]
    [InlineData(ExtraUsageAction.Pause, ExtraUsageState.Paused)]
    [InlineData(ExtraUsageAction.Fallback, ExtraUsageState.Fallback)]
    public async Task A_pause_and_a_fallback_stand_after_another_refusal(ExtraUsageAction action, ExtraUsageState state)
    {
        var store = await Create();
        _ = await store.RefusedAsync(_first, 100, _noon, Token);

        Expect.Equal(state, (await store.DecideAsync(new(_first, action), _noon.AddSeconds(1), Token)).Value.State);

        Expect.Equal(state, (await store.RefusedAsync(_first, 100, _noon.AddSeconds(2), Token)).Value.State);
    }

    [Fact]
    public async Task A_request_bigger_than_the_approval_asks_again_and_an_equal_one_does_not()
    {
        var store = await Create();
        _ = await store.RefusedAsync(_first, 100, _noon, Token);

        var approved = (await store.DecideAsync(new(_first, ExtraUsageAction.Approve), _noon.AddSeconds(1), Token)).Value;
        Expect.Equal(ExtraUsageState.Approved, (await store.RefusedAsync(_first, 100, _noon.AddSeconds(2), Token)).Value.State);
        var next = (await store.RefusedAsync(_first, 150, _noon.AddSeconds(2), Token)).Value;

        Expect.Equal((ExtraUsageState.Approved, 100L), (approved.State, approved.MaxMicroUsd));
        Expect.Equal((ExtraUsageState.Asking, 150L, _noon.AddSeconds(2)), (next.State, next.NeededMicroUsd, next.AskedAt));
    }

    [Fact]
    public async Task An_approval_below_the_need_changes_nothing()
    {
        var store = await Create();
        _ = await store.RefusedAsync(_first, 100, _noon, Token);

        var refused = await store.DecideAsync(new(_first, ExtraUsageAction.Approve, 99), _noon, Token);

        Expect.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);
        Expect.Equal(ExtraUsageState.Asking, (await store.ListAsync(_noon, Token)).Value.Single().State);
    }

    [Fact]
    public async Task An_ask_ends_with_its_utc_day()
    {
        var store = await Create();
        _ = await store.RefusedAsync(_first, 100, _noon, Token);
        _ = await store.DecideAsync(new(_first, ExtraUsageAction.Pause), _noon, Token);

        Expect.Equal(0, (await store.ListAsync(_noon.AddDays(1), Token)).Value.Count);
        Expect.Equal(SindriErrors.ExtraUsageUnknown.Code, (await store.DecideAsync(new(_first, ExtraUsageAction.Approve), _noon.AddDays(1), Token)).Error.Code);
        Expect.Equal(ExtraUsageState.Asking, (await store.RefusedAsync(_first, 100, _noon.AddDays(1), Token)).Value.State);
    }

    [Fact]
    public async Task An_answer_for_a_launch_that_never_asked_is_unknown()
    {
        var store = await Create();

        Expect.Equal(SindriErrors.ExtraUsageUnknown.Code, (await store.DecideAsync(new(_first, ExtraUsageAction.Pause), _noon, Token)).Error.Code);
    }
}
