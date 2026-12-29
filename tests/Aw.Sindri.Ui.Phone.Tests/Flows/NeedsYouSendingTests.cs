using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>While an answer is on its way its card says so, and a tap on another card says to wait.</summary>
[Trait("Lane", "unit")]
public sealed class NeedsYouSendingTests : IDisposable
{
    private const string Sending = "Sending\u2026";
    private const string Wait = "Another answer is still being sent. Wait, then tap again.";
    private const string Reading = "The list is being read again. Wait, then tap again.";

    private readonly CannedSindri _sindri = new();
    private readonly FakeAppLock _owner = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly NeedsYouViewModel _tab;

    public NeedsYouSendingTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), _owner, _clock);
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task The_card_says_sending_from_the_tap_until_the_answer_is_taken()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        _sindri.On(Waits.Answer("DEC-1"), """{"commandId":"c1","sequence":2}""");
        await _tab.Load();
        var card = _tab.Cards[0];
        var held = _sindri.Hold(Waits.Answer("DEC-1"));

        var tap = Approve(card);

        Assert.Equal(Sending, card.Going.Text);
        Assert.Null(_tab.Cards[1].Going.Text);

        held.SetResult();
        await tap;

        Assert.Null(card.Going.Text);
    }

    [Fact]
    public async Task The_line_goes_when_the_link_is_lost_under_the_answer()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        await _tab.Load();
        var card = _tab.Cards[0];
        _sindri.Drop(Waits.Answer("DEC-1"));
        var held = _sindri.Hold(Waits.Answer("DEC-1"));
        var tap = Approve(card);

        // the route has no answer: the connection drops
        held.SetResult();
        await tap;

        Assert.Null(card.Going.Text);
        Assert.NotNull(_tab.Refused.Text);
    }

    [Fact]
    public async Task The_line_stands_while_the_owner_is_asked_and_goes_when_they_say_no()
    {
        Waits.Decisions(_sindri, risky: true, "DEC-1");
        await _tab.Load();
        var card = _tab.Cards[0];
        _owner.Waits = new TaskCompletionSource<bool>();

        var tap = Approve(card);
        Assert.Equal(Sending, card.Going.Text);

        _owner.Waits.SetResult(false);
        await tap;

        Assert.Null(card.Going.Text);
        Assert.Empty(Sent);
    }

    [Fact]
    public async Task A_tap_on_a_second_card_says_to_wait_and_sends_nothing()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        await _tab.Load();
        var (first, second) = (_tab.Cards[0], _tab.Cards[1]);
        var held = _sindri.Hold(Waits.Answer("DEC-1"));
        var tap = Approve(first);

        await Approve(second);

        Assert.Equal(Wait, second.Going.Text);
        Assert.Equal(Sending, first.Going.Text);
        Assert.Equal([Waits.Answer("DEC-1")], Sent, StringComparer.Ordinal);

        held.SetResult();
        await tap;

        Assert.Null(first.Going.Text);
        Assert.Null(second.Going.Text);
    }

    [Fact]
    public async Task Leaving_the_tab_takes_the_wait_line_and_leaves_the_one_that_is_still_true()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        await _tab.Load();
        var (first, second) = (_tab.Cards[0], _tab.Cards[1]);
        var held = _sindri.Hold(Waits.Answer("DEC-1"));
        var tap = Approve(first);
        await Approve(second);

        ((IPhoneTab)_tab).Shown(on: false);

        Assert.Null(second.Going.Text);
        Assert.Equal(Sending, first.Going.Text);

        held.SetResult();
        await tap;
    }

    [Fact]
    public async Task A_read_while_the_answer_is_on_its_way_keeps_the_line()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        await _tab.Load();
        var held = _sindri.Hold(Waits.Answer("DEC-1"));
        var tap = Approve(_tab.Cards[0]);

        await _tab.Load();

        Assert.Equal(Sending, _tab.Cards[0].Going.Text);

        held.SetResult();
        await tap;
    }

    [Fact]
    public async Task The_line_goes_once_the_answer_is_taken_and_a_tap_before_the_new_list_sends_nothing()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        await _tab.Load();
        var (first, second) = (_tab.Cards[0], _tab.Cards[1]);
        var held = _sindri.Hold(Waits.Answer("DEC-1"));
        var tap = Approve(first);
        await Approve(second);
        var read = _sindri.Hold(Waits.Rows);

        held.SetResult();
        await Until(() => _sindri.Calls.Count(static c => string.Equals(c, Waits.Rows, StringComparison.Ordinal)) == 2);

        // the answer was taken, the new list is not here yet
        Assert.Null(first.Going.Text);
        Assert.Null(second.Going.Text);

        await Approve(second);
        await first.Choices.Single(static c => !c.IsYes).Send.Run();

        Assert.Equal((Reading, Reading), (first.Going.Text, second.Going.Text));
        Assert.Equal([Waits.Answer("DEC-1")], Sent, StringComparer.Ordinal);

        read.SetResult();
        await tap;

        Assert.Null(first.Going.Text);
        Assert.Null(second.Going.Text);
    }

    // The line goes from its card, so the ones under it move up under a finger.
    [Fact]
    public async Task A_tap_right_after_the_line_went_counts_as_one_after_a_move()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        _sindri.Drop(Waits.Answer("DEC-1"));
        await _tab.Load();
        await Approve(_tab.Cards[0]);

        await Approve(_tab.Cards[1]);

        Assert.Equal(PhoneLabels.ListMoved, _tab.Refused.Text);
        Assert.Equal([Waits.Answer("DEC-1")], Sent, StringComparer.Ordinal);
    }

    private IEnumerable<string> Sent => _sindri.Calls.Where(static c => c.StartsWith("POST ", StringComparison.Ordinal));

    private static Task Approve(NeedsYouCard card) => card.Choices.Single(static c => c.IsYes).Send.Run();

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 5000 && !done(); i++)
        {
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.True(done());
    }
}
