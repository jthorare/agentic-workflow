using Aw.Sindri.Core;
using Aw.Sindri.Core.Home;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Home;

/// <summary>The snooze picker's presets and typed text (home spec §5.3). The clock sits in a fixed UTC-5 zone; the base day is Thursday 2026-12-03.</summary>
public sealed class HomeSnoozeWhenTests
{
    private static readonly TimeSpan _zone = TimeSpan.FromHours(-5);

    private static FakeTimeProvider ClockAt(int hour, int minute = 0, int day = 3)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, day, hour, minute, 0, _zone));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test", _zone, "test", "test"));
        return clock;
    }

    private static DateTimeOffset Local(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, _zone);

    private static void AssertParses(string text, FakeTimeProvider clock, DateTimeOffset expected)
    {
        var result = HomeSnoozeWhen.Parse(text, clock);

        Assert.True(result.IsSuccess, text);
        Assert.Equal(expected, result.Value);
    }

    private static void AssertPreset(string key, FakeTimeProvider clock, DateTimeOffset expected)
    {
        var result = HomeSnoozeWhen.Preset(key, clock);

        Assert.True(result.IsSuccess, key);
        Assert.Equal(expected, result.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public void Snooze_typed_friday_14_00_on_a_thursday_is_tomorrow_14_00() =>
        AssertParses("fri 14:00", ClockAt(10), Local(2026, 12, 4, 14));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_typed_weekday_that_is_today_but_past_means_next_week() =>
        AssertParses("thu 9:00", ClockAt(10), Local(2026, 12, 10, 9));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_over_365_days_is_code_008()
    {
        var result = HomeSnoozeWhen.Parse("in 400d", ClockAt(10));

        Assert.True(result.IsError);
        Assert.Equal("SND-HOME-008", result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Snooze_in_the_past_is_code_008()
    {
        var result = HomeSnoozeWhen.Parse("today 9:00", ClockAt(10));

        Assert.True(result.IsError);
        Assert.Equal("SND-HOME-008", result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Snooze_later_today_before_14_00_is_17_00() =>
        AssertPreset("later-today", ClockAt(10), Local(2026, 12, 3, 17));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_later_today_after_14_00_is_three_hours_on() =>
        AssertPreset("later-today", ClockAt(15, 30), Local(2026, 12, 3, 18, 30));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_tomorrow_preset_is_9_00_the_next_day() =>
        AssertPreset("tomorrow", ClockAt(10), Local(2026, 12, 4, 9));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_monday_preset_is_the_next_monday_9_00() =>
        AssertPreset("monday", ClockAt(10), Local(2026, 12, 7, 9));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_monday_preset_on_a_monday_is_a_week_on() =>
        AssertPreset("monday", ClockAt(8, day: 7), Local(2026, 12, 14, 9));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_next_week_preset_is_the_same_weekday_9_00() =>
        AssertPreset("next-week", ClockAt(10), Local(2026, 12, 10, 9));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_in_2h_adds_two_hours() =>
        AssertParses("in 2h", ClockAt(10), Local(2026, 12, 3, 12));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_nov_20_after_that_day_passed_means_next_year_9_00() =>
        AssertParses("nov 20", ClockAt(10), Local(2027, 11, 20, 9));

    [Fact, Trait("Lane", "unit")]
    public void Snooze_tomorrow_typed_with_a_time_uses_the_time() =>
        AssertParses("tomorrow 2pm", ClockAt(10), Local(2026, 12, 4, 14));

    [Theory, Trait("Lane", "unit")]
    [InlineData("blah")]
    [InlineData("")]
    [InlineData("nov 31")]
    [InlineData("fri 25:00")]
    [InlineData("in h")]
    public void Snooze_text_that_cannot_be_read_is_code_007(string text)
    {
        var result = HomeSnoozeWhen.Parse(text, ClockAt(10));

        Assert.True(result.IsError);
        Assert.Equal("SND-HOME-007", result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Snooze_unknown_preset_is_code_007()
    {
        var result = HomeSnoozeWhen.Preset("someday", ClockAt(10));

        Assert.True(result.IsError);
        Assert.Equal("SND-HOME-007", result.Error.Code);
    }
}
