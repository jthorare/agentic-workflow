using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class SwitcherCoverTests
{
    private readonly FakeCoverSurface _surface = new();
    private readonly List<TaskCompletionSource> _frames = [];
    private readonly SwitcherCover _cover;

    public SwitcherCoverTests()
    {
        _cover = new SwitcherCover(_surface, () =>
        {
            _frames.Add(new TaskCompletionSource());
            return _frames[^1].Task;
        });
    }

    [Fact]
    public void Leaving_covers_the_app_before_the_app_is_told() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        Assert.Equal(["end editing", "raise", "leave"], _surface.Log);
    });

    [Fact]
    public void Leaving_twice_puts_up_one_cover_and_puts_the_keyboard_away_each_time() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        await _cover.Leave(Step("leave"));
        Assert.Equal(["end editing", "raise", "leave", "end editing", "leave"], _surface.Log);
    });

    [Fact]
    public void The_cover_comes_down_only_after_the_frame_and_one_refresh() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        var returned = _cover.Return(Step("return"));
        await Settle();
        Assert.Equal((true, 1, 0), (_surface.IsUp, _frames.Count, _surface.TicksAsked));

        _frames[0].SetResult();
        await Settle();
        Assert.Equal((true, 1), (_surface.IsUp, _surface.TicksAsked));

        _surface.Tick();
        await returned;
        Assert.False(_surface.IsUp);
        Assert.Equal(["end editing", "raise", "leave", "return", "lower"], _surface.Log);
    });

    [Fact]
    public void It_does_not_wait_for_the_whole_return_which_may_wait_for_links_to_close() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        var closing = new TaskCompletionSource();
        var returned = _cover.Return(() => closing.Task);
        await Draw(0);
        Assert.False(_surface.IsUp);
        Assert.False(returned.IsCompleted);
        closing.SetResult();
        await returned;
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Leaving_again_before_the_cover_came_down_keeps_it(bool afterTheFrame) => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        var first = _cover.Return(Step("return"));
        if (afterTheFrame)
        {
            _frames[0].SetResult();
            await Settle();
        }

        await _cover.Leave(Step("leave"));
        _ = _frames[0].TrySetResult();
        await Settle();
        _surface.Tick();
        await first;
        Assert.True(_surface.IsUp);
        Assert.Equal(1, _surface.Log.Count(static s => string.Equals(s, "raise", StringComparison.Ordinal)));

        var second = _cover.Return(Step("return"));
        await Draw(1);
        await second;
        Assert.False(_surface.IsUp);
    });

    [Fact]
    public void A_frame_that_fails_is_asked_for_again_after_a_refresh_until_one_is_drawn() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        var returned = _cover.Return(Step("return"));
        for (var failed = 0; failed < 2; failed++)
        {
            _frames[failed].SetException(new InvalidOperationException("no frame"));
            await Settle();
            Assert.Equal((true, failed + 1), (_surface.IsUp, _frames.Count));
            _surface.Tick();
            await Settle();
            Assert.Equal((true, failed + 2), (_surface.IsUp, _frames.Count));
        }

        await Draw(2);
        await returned;
        Assert.False(_surface.IsUp);
        Assert.Equal(3, _frames.Count);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_failed_frame_an_app_that_leaves_is_asked_for_no_more_and_stays_covered(bool afterTheRefresh) => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        var returned = _cover.Return(Step("return"));
        _frames[0].SetException(new InvalidOperationException("no frame"));
        await Settle();
        if (afterTheRefresh)
        {
            _surface.Tick();
            await Settle();
            await _cover.Leave(Step("leave"));
            _frames[1].SetException(new InvalidOperationException("no frame"));
            await Settle();
        }
        else
        {
            await _cover.Leave(Step("leave"));
        }

        _surface.Tick();
        await returned;
        Assert.True(_surface.IsUp);
        Assert.Equal(afterTheRefresh ? 2 : 1, _frames.Count);
    });

    [Fact]
    public void A_second_return_without_a_leave_between_asks_for_nothing_more() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        var first = _cover.Return(Step("return"));
        var second = _cover.Return(Step("return"));
        await second;
        _ = Assert.Single(_frames);

        await Draw(0);
        await first;
        Assert.Equal(1, _surface.Log.Count(static s => string.Equals(s, "lower", StringComparison.Ordinal)));
        _ = Assert.Single(_frames);
    });

    [Fact]
    public void A_frame_that_never_comes_keeps_the_cover_and_the_next_return_takes_it_down() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        var first = _cover.Return(Step("return"));
        await Settle();
        Assert.True(_surface.IsUp);
        Assert.False(first.IsCompleted);

        await _cover.Leave(Step("leave"));
        var second = _cover.Return(Step("return"));
        await Draw(1);
        await second;
        Assert.False(_surface.IsUp);
    });

    [Fact]
    public void An_app_that_returns_without_having_left_asks_for_no_frame() => UiPump.Run(async () =>
    {
        await _cover.Return(Step("return"));
        Assert.Equal(["return"], _surface.Log);
        Assert.Empty(_frames);
    });

    [Fact]
    public void A_leave_that_fails_leaves_the_cover_up() => UiPump.Run(async () =>
    {
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => _cover.Leave(static () => throw new InvalidOperationException("boom")));
        Assert.True(_surface.IsUp);
    });

    [Fact]
    public void A_return_that_fails_at_once_leaves_the_cover_up() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => _cover.Return(static () => throw new InvalidOperationException("boom")));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => _cover.Return(static () => Task.FromException(new InvalidOperationException("boom"))));
        Assert.True(_surface.IsUp);
        Assert.Empty(_frames);
    });

    [Fact]
    public void A_return_that_fails_later_is_told_though_no_frame_comes() => UiPump.Run(async () =>
    {
        await _cover.Leave(Step("leave"));
        var closing = new TaskCompletionSource();
        var returned = _cover.Return(() => closing.Task);
        closing.SetException(new InvalidOperationException("boom"));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => returned);
        Assert.True(_surface.IsUp);
    });

    [Fact]
    public void Back_after_the_lock_time_the_lock_is_the_page_when_the_frame_is_asked_for() => UiPump.Run(async () =>
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        await rig.On<LockViewModel>().Unlock.Run();
        var asked = new List<bool>();
        var surface = new FakeCoverSurface();
        var told = new List<string?>();
        var cover = new SwitcherCover(surface, () =>
        {
            asked.Add(rig.App is { Page: LockViewModel { Asks: true }, Cover: null });
            return Task.CompletedTask;
        });

        await cover.Leave(rig.App.Leave);
        rig.Clock.Advance(TimeSpan.FromMinutes(5));
        rig.App.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        var returned = cover.Return(() =>
        {
            var task = rig.App.Return();

            // Both are told in the call, so they stand before the frame is asked for.
            Assert.Equal(["Page", "Cover"], told);
            return task;
        });
        await Settle();
        surface.Tick();
        await returned;
        Assert.Equal([true], asked);
        Assert.False(surface.IsUp);
    });

    private static async Task Settle()
    {
        for (var turn = 0; turn < 5; turn++)
        {
            await Task.Yield();
        }
    }

    private Func<Task> Step(string name) => () =>
    {
        _surface.Log.Add(name);
        return Task.CompletedTask;
    };

    // The frame is drawn and the screen refreshes.
    private async Task Draw(int frame)
    {
        _frames[frame].SetResult();
        await Settle();
        _surface.Tick();
        await Settle();
    }
}
