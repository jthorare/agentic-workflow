using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

/// <summary>Every time a person reads follows the phone's 12 or 24 hour clock and its region, and one from before today names its day.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneClockTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 28, 23, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _tonight = new(2026, 12, 28, 21, 41, 0, TimeSpan.Zero);

    private readonly FakePhoneSystem _system = new();
    private readonly PhoneClock _clock;

    public PhoneClockTests()
    {
        var time = new FakeTimeProvider(_now);
        time.SetLocalTimeZone(TimeZoneInfo.Utc);
        _clock = new PhoneClock(time, _system);
    }

    [Theory]
    [InlineData(false, false, 0, "9:41\u00a0PM")]
    [InlineData(true, false, 0, "21:41")]
    [InlineData(false, false, -1, "yesterday 9:41\u00a0PM")]
    [InlineData(true, true, -1, "yesterday 21:41")]
    [InlineData(false, false, -5, "Dec 23 9:41\u00a0PM")]
    [InlineData(true, true, -5, "23 Dec 21:41")]
    [InlineData(false, false, -370, "Dec 23, 2025 9:41\u00a0PM")]
    [InlineData(true, true, -370, "23 Dec 2025 21:41")]
    public void A_time_that_has_been(bool twentyFour, bool dayFirst, int days, string said)
    {
        (_system.Uses24HourClock, _system.DayBeforeMonth) = (twentyFour, dayFirst);

        Assert.Equal(said, CardReplyLine.When(_tonight.AddDays(days), _clock));
    }

    [Fact]
    public void A_change_of_the_setting_counts_the_next_time_it_is_asked()
    {
        var bubble = new ChatBubble(new MateMessageView(1, "mate", _tonight, "Done."), _clock);
        Assert.Equal("9:41\u00a0PM", bubble.Caption);

        _system.Uses24HourClock = true;

        Assert.Equal("21:41", bubble.Caption);
    }

    [Theory]
    [InlineData(false, "yesterday 9:41\u00a0PM")]
    [InlineData(true, "yesterday 21:41")]
    public void A_message_from_before_today_names_its_day(bool twentyFour, string said)
    {
        _system.Uses24HourClock = twentyFour;

        Assert.Equal(said, new ChatBubble(new MateMessageView(1, "mate", _tonight.AddDays(-1), "Done."), _clock).Caption);
    }

    [Theory]
    [InlineData(false, "Dec 23, 9:41\u00a0PM")]
    [InlineData(true, "23 Dec, 9:41\u00a0PM")]
    public void A_dated_time_takes_the_regions_order(bool dayFirst, string said)
    {
        _system.DayBeforeMonth = dayFirst;

        Assert.Equal(said, PhoneTime.Of(_clock).Dated(_tonight.AddDays(-5)));
    }

    [Theory]
    [InlineData(false, -5, "last connected Dec 23")]
    [InlineData(true, -5, "last connected 23 Dec")]
    [InlineData(false, -370, "last connected Dec 23, 2025")]
    [InlineData(true, -370, "last connected 23 Dec 2025")]
    public void A_computers_last_day_takes_the_regions_order(bool dayFirst, int days, string said)
    {
        var saved = new SavedComputer(PhoneRig.Studio, LastConnected: _now.AddDays(days));

        Assert.EndsWith(said, ComputerLine.For(saved, LinkState.Idle, _now, dayFirst).Line, StringComparison.Ordinal);
    }

    // the app wraps its head's clock once; without that, every screen would write 24 hours on every phone
    [Fact]
    public void The_app_s_tabs_write_a_chat_time_and_a_board_s_last_read_as_the_phone_does()
    {
        const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        PhoneTabContext? given = null;
        rig.Tabs = [new PhoneTabKind("Probe", context => { given = context; return new Probe(); }, static () => new object())];
        rig.Sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        rig.Sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[],"prOnly":[],"leftBehind":0}}""");
        (string? Chat, string? Board) said = default;

        rig.Run(async () =>
        {
            await rig.Paired(PhoneRig.Studio);
            await rig.Tap();
            _ = await rig.Until<HomeViewModel>();
            var context = Assert.IsType<PhoneTabContext>(given);
            var boards = Assert.IsType<BoardsViewModel>(PhoneTabs.All.Single(static t => string.Equals(t.Label, "Boards", StringComparison.Ordinal)).Make(context));
            await boards.Load();
            ((IPhoneTab)boards).LinkLost();
            said = (new ChatBubble(new MateMessageView(1, "mate", rig.Clock.GetUtcNow(), "Done."), context.Clock).Caption, boards.Old);
        });

        Assert.Equal(("12:00\u00a0AM", "Last read 12:00\u00a0AM"), said);
    }

    private sealed class Probe : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);
    }
}
