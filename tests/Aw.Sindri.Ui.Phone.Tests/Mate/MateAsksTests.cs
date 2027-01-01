using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>The questions that wait for the Mate: they are read while the tab shows, and an answer goes out once.</summary>
[Lane(TestLane.Unit)]
public sealed class MateAsksTests
{
    private static readonly Error _lost = SindriUiErrors.Unreachable.With("the link dropped");

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<string> _answers = [];
    private Result<MateAskView[]> _open = new[] { Ask("a", 0), Ask("b", 1), Ask("c", 2) with { Status = "answered" } };
    private Func<Task<Result<MateAskView>>> _answer = static () => Task.FromResult<Result<MateAskView>>(Ask("a", 0));
    private int _reads;

    [Fact]
    public void Open_questions_show_oldest_first_and_reading_stops_off_the_screen()
    {
        using var asks = Shown();
        Assert.Equal(["a", "b"], asks.Items.Select(static i => i.Id), StringComparer.Ordinal);
        Assert.Equal("2 questions for the Mate", asks.Banner);

        asks.Shown(on: false);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(1, _reads);
    }

    [Fact]
    public async Task An_answer_goes_out_once_and_takes_the_question_off()
    {
        var sent = new TaskCompletionSource<Result<MateAskView>>();
        _answer = () => sent.Task;
        using var asks = Shown();
        var card = asks.Items[0];
        Assert.False(card.CanSend);
        card.Reply = " Raise it to five. ";

        var first = card.Send.Run();
        await card.Send.Run();
        Assert.False(card.CanSend);
        sent.SetResult(Ask("a", 0));
        await first;

        Assert.Equal(["a: Raise it to five."], _answers);
        Assert.Equal(("b", "Answer sent."), (Assert.Single(asks.Items).Id, asks.Status));
    }

    [Fact]
    public async Task A_lost_answer_keeps_the_text_and_can_be_tried_again()
    {
        _answer = static () => Task.FromResult<Result<MateAskView>>(_lost);
        using var asks = Shown();
        var card = asks.Items[0];
        card.Reply = "Five.";

        await card.Send.Run();

        Assert.Equal(("Five.", true), (card.Reply, card.CanSend));
        Assert.Contains("Try again", card.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_question_answered_elsewhere_goes_unless_an_answer_is_typed()
    {
        using var asks = Shown();
        var typed = asks.Items[0];
        typed.Reply = "Five.";
        _open = Array.Empty<MateAskView>();

        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Same(typed, Assert.Single(asks.Items));
        Assert.Equal((true, false, "Five."), (typed.IsGone, typed.CanSend, typed.Reply));
        asks.Forget();
        Assert.False(asks.HasAny);
    }

    [Fact]
    public void A_failed_read_keeps_what_shows_and_an_older_computer_is_not_asked_again()
    {
        using var asks = Shown(static (error, _) => string.Equals(error.Code, "SND-AUTH-002", StringComparison.Ordinal) ? "old" : null);
        var card = asks.Items[0];
        _open = _lost;
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Same(card, asks.Items[0]);

        _open = new Error("SND-AUTH-002", ErrorKind.Forbidden, "no");
        _clock.Advance(TimeSpan.FromSeconds(10));
        var reads = _reads;
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(3, reads);
        Assert.Equal(reads, _reads);
    }

    private static MateAskView Ask(string id, int minute) => new(id, "crd_1", "waiting", "May I raise it?", "Codex", KnownInstants.Epoch.AddMinutes(minute), "typed");

    private MateAsksViewModel Shown(Func<Error, string, string?>? mismatch = null)
    {
        var asks = new MateAsksViewModel(SampleMatePorts.Of(_clock) with
        {
            Asks = _ =>
            {
                _reads++;
                return Task.FromResult(_open);
            },
            Answer = (id, body, _) =>
            {
                _answers.Add($"{id}: {body.Answer}");
                return _answer();
            },
            Mismatch = mismatch ?? (static (_, _) => null),
        });
        asks.Shown(on: true);
        return asks;
    }
}
