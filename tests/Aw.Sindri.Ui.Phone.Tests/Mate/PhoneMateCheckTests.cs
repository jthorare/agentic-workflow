using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>A tap that only reads what runs (issue 6138) shows that it is looking, and the look ends in every case.</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneMateCheckTests
{
    private const string NoAnswer = "No answer from your computer. Check that it is awake and that Sindri runs on it.";
    private static readonly TimeSpan _seen = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(5);   // why: a look that never ends fails, not hangs
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private Func<Task<Result<MateStatusView>>> _read = static () => Task.FromResult<Result<MateStatusView>>(SindriUiErrors.Unreachable.With("the link dropped"));
    private int _reads;
    private int _starts;

    [Fact]
    public void The_tap_shows_at_once_that_it_looks_and_a_second_one_does_nothing() => UiPump.Run(async () =>
    {
        using var mate = await Unread();
        var answer = Held();

        var look = mate.Act.Run();

        Assert.Equal((true, true, "Checking…", true), (mate.IsChecking, mate.IsWaiting, mate.ActionLabel, mate.ShowsAction));
        Assert.False(mate.Act.CanExecute(parameter: null));
        await mate.Act.Run();
        Assert.Equal(2, _reads);
        answer.SetResult(Running());
        _clock.Advance(_seen);
        await look.WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.Equal((false, "Restart", string.Empty, 0), (mate.IsChecking, mate.ActionLabel, mate.Message, _starts));
    });

    [Fact]
    public void A_quick_answer_is_shown_only_after_the_look_was_seen() => UiPump.Run(async () =>
    {
        using var mate = await Unread();
        _read = static () => Task.FromResult<Result<MateStatusView>>(Running());

        var look = mate.Act.Run();
        _clock.Advance(TimeSpan.FromMilliseconds(500));
        await Task.Yield();

        Assert.True(mate.IsChecking);
        _clock.Advance(TimeSpan.FromMilliseconds(500));
        await look.WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.False(mate.IsChecking);
    });

    [Fact]
    public void A_look_without_an_answer_says_what_to_look_at() => UiPump.Run(async () =>
    {
        using var mate = await Unread();

        var look = mate.Act.Run();
        _clock.Advance(_seen);
        await look.WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Equal((false, NoAnswer, "Try again"), (mate.IsChecking, mate.Message, mate.ActionLabel));
    });

    [Theory]
    [InlineData("cancelled")]
    [InlineData("left")]
    [InlineData("disposed")]
    public void A_look_ends_without_an_answer_when(string how) => UiPump.Run(async () =>
    {
        using var mate = await Unread();
        var answer = Held();
        var look = mate.Act.Run();

        if (string.Equals(how, "left", StringComparison.Ordinal))
        {
            mate.Shown(on: false);
        }
        else if (string.Equals(how, "disposed", StringComparison.Ordinal))
        {
            mate.Dispose();
        }
        else
        {
            answer.SetCanceled(TestContext.Current.CancellationToken);
        }

        await look.WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.False(mate.IsChecking);
    });

    [Fact]
    public void Try_again_on_a_slow_start_looks_and_starts_nothing() => UiPump.Run(async () =>
    {
        _read = static () => Task.FromResult<Result<MateStatusView>>(new MateStatusView("stopped", "snd-mate"));
        using var mate = Mate();
        await mate.Refresh(TestContext.Current.CancellationToken);
        mate.Shown(on: true);
        await mate.Act.Run();
        var start = mate.Confirm.Run();
        _clock.Advance(TimeSpan.FromSeconds(30));
        await Task.Yield();
        var answer = Held();

        var look = mate.Act.Run();

        Assert.Equal((true, "Checking…"), (mate.IsChecking, mate.ActionLabel));
        await mate.Act.Run();
        answer.SetResult(new MateStatusView("stopped", "snd-mate"));
        _clock.Advance(_seen);
        await look.WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.Equal((false, "Check again", 1), (mate.IsChecking, mate.ActionLabel, _starts));
        Assert.False(start.IsCompleted);
    });

    private static MateStatusView Running() => new("running", "snd-mate");

    private TaskCompletionSource<Result<MateStatusView>> Held()
    {
        var answer = new TaskCompletionSource<Result<MateStatusView>>();
        _read = () => answer.Task;
        return answer;
    }

    private PhoneMateViewModel Mate()
    {
        Task<Result<MateStatusView>> Send()
        {
            _starts++;
            return new TaskCompletionSource<Result<MateStatusView>>().Task;
        }

        return new PhoneMateViewModel(
            _ =>
            {
                _reads++;
                return _read();
            },
            _ => Send(),
            _ => Send(),
            static target => new NoTerminal(),
            _clock);
    }

    // A tab on screen whose read failed: it offers "Try again".
    private async Task<PhoneMateViewModel> Unread()
    {
        var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(TestContext.Current.CancellationToken);
        return mate;
    }

    private sealed class NoTerminal : IWallTerminal
    {
        public Control View => null!;   // why: nothing is drawn here

        public void Dispose()
        {
        }
    }
}
