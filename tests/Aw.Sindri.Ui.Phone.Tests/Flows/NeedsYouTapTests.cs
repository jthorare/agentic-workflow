using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A tap answers the card it was meant for, or it isn't sent and the screen says so.</summary>
[Trait("Lane", "unit")]
public sealed class NeedsYouTapTests : IDisposable
{
    private readonly CannedSindri _sindri = new();
    private readonly FakeAppLock _owner = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly NeedsYouViewModel _tab;

    public NeedsYouTapTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), _owner, _clock);
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task The_owner_check_names_the_choice_and_the_card()
    {
        Waits.Decisions(_sindri, risky: true, "DEC-1", "DEC-2");
        await _tab.Load();

        await Approve(1);

        Assert.Equal(["Approve: Title of DEC-2"], _owner.Reasons, StringComparer.Ordinal);
        Assert.Equal([Waits.Answer("DEC-2")], Sent, StringComparer.Ordinal);
    }

    [Fact]
    public void The_text_of_the_check_is_one_short_line_that_starts_with_the_choice()
    {
        var asked = PhoneLabels.Confirm("Approve", "Ship it?\n\u202EDecline: " + new string('x', 500));

        Assert.StartsWith("Approve: Ship it? Decline: xxx", asked, StringComparison.Ordinal);
        Assert.True(asked.Length <= 180, asked);
    }

    [Fact]
    public async Task A_tap_right_after_the_list_moved_is_not_sent_and_says_so_and_a_moment_later_it_is()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        await _tab.Load();
        Waits.Decisions(_sindri, risky: false, "DEC-2");
        await _tab.Load();

        _clock.Advance(TimeSpan.FromMilliseconds(499));
        await Approve(0);
        Assert.Empty(Sent);
        Assert.Contains("wasn't sent", _tab.Refused.Text, StringComparison.Ordinal);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await Approve(0);
        Assert.Equal([Waits.Answer("DEC-2")], Sent, StringComparer.Ordinal);
        Assert.Null(_tab.Refused.Text);
    }

    [Fact]
    public async Task A_read_that_moves_nothing_holds_no_tap_back()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        await _tab.Load();
        await _tab.Load();

        await Approve(0);

        Assert.Equal([Waits.Answer("DEC-1")], Sent, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_yes_whose_card_went_while_the_owner_was_asked_is_not_sent()
    {
        Waits.Decisions(_sindri, risky: true, "DEC-1", "DEC-2");
        await _tab.Load();
        _owner.Waits = new TaskCompletionSource<bool>();
        var tap = Approve(0);
        Waits.Decisions(_sindri, risky: true, "DEC-2");
        await _tab.Load();

        _owner.Waits.SetResult(true);
        await tap;

        Assert.Empty(Sent);
        Assert.Contains("wasn't sent", _tab.Refused.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task While_a_person_touches_a_card_nothing_moves_and_what_is_new_waits_at_the_end()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-2", "DEC-3");
        await _tab.Load();
        _tab.Hold(on: true);

        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-3");
        await _tab.Load();
        Assert.Equal(["Title of DEC-2", "Title of DEC-3", "Title of DEC-1"], Titles, StringComparer.Ordinal);
        Assert.Equal("2", _tab.Badge);

        await Approve(1);
        Assert.Equal([Waits.Answer("DEC-3")], Sent, StringComparer.Ordinal);
        Assert.Equal(["Title of DEC-1", "Title of DEC-3"], Titles, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_held_card_that_is_no_longer_open_is_not_answered()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        await _tab.Load();
        _tab.Hold(on: true);
        Waits.Decisions(_sindri, risky: false, "DEC-2");
        await _tab.Load();

        await Approve(0);

        Assert.Empty(Sent);
        Assert.Contains("wasn't sent", _tab.Refused.Text, StringComparison.Ordinal);
        Assert.Equal(["Title of DEC-2"], Titles, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Letting_go_brings_the_list_up_to_date()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        await _tab.Load();
        _tab.Hold(on: true);
        Waits.Decisions(_sindri, risky: false, "DEC-2");
        await _tab.Load();

        _tab.Hold(on: false);

        Assert.Equal(["Title of DEC-2"], Titles, StringComparer.Ordinal);
        await Approve(0);
        Assert.Empty(Sent);
    }

    [Fact]
    public async Task An_older_read_cannot_replace_a_newer_one()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        var held = _sindri.Hold(Waits.Rows);
        var older = _tab.Load();
        Waits.Decisions(_sindri, risky: false, "DEC-1", "DEC-2");
        await _tab.Load();

        held.SetResult();
        await older;

        Assert.Equal(["Title of DEC-1", "Title of DEC-2"], Titles, StringComparer.Ordinal);
    }

    private IEnumerable<string> Titles => _tab.Cards.Select(static c => c.Title);

    private IEnumerable<string> Sent => _sindri.Calls.Where(static c => c.StartsWith("POST ", StringComparison.Ordinal));

    private Task Approve(int card) => _tab.Cards[card].Choices.Single(static c => c.IsYes).Send.Run();
}
