using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Digests;

namespace Aw.Sindri.Tests.Digests;

/// <summary>When a digest is due (issue 5255): one due time a day, one catch-up after any gap, one on each daylight-saving day, and none inside the quiet hours.</summary>
[Lane(TestLane.Unit)]
public sealed class DigestScheduleTests
{
    private const string LosAngeles = "America/Los_Angeles";   // 2026: clocks go 02:00 -> 03:00 on March 8 and 02:00 -> 01:00 on November 1

    [Fact]
    public void Nothing_is_due_before_the_delivery_time_and_the_day_is_due_at_it()
    {
        var schedule = Schedule(at: "09:00");
        var handled = At("2026-06-01T09:00:00-07:00");

        Assert.Null(schedule.Due(handled, At("2026-06-02T08:59:59-07:00")));
        Assert.Equal(At("2026-06-02T09:00:00-07:00"), schedule.Due(handled, At("2026-06-02T09:00:00-07:00")));
    }

    [Fact]
    public void A_handled_due_time_is_not_due_again()
    {
        var schedule = Schedule(at: "09:00");
        var due = At("2026-06-02T09:00:00-07:00");

        Assert.Null(schedule.Due(due, due));
        Assert.Null(schedule.Due(due, At("2026-06-02T23:59:00-07:00")));
    }

    [Fact]
    public void Five_missed_days_are_one_catch_up_at_the_newest_due_time()
    {
        var schedule = Schedule(at: "09:00");
        var now = At("2026-06-07T14:20:00-07:00");

        var due = schedule.Due(At("2026-06-02T09:00:00-07:00"), now);

        Assert.Equal(At("2026-06-07T09:00:00-07:00"), due);
        Assert.Null(schedule.Due(due!.Value, now));
    }

    [Fact]
    public void A_clock_set_back_before_the_handled_time_is_not_due() =>
        Assert.Null(Schedule(at: "09:00").Due(At("2026-06-02T09:00:00-07:00"), At("2026-06-01T12:00:00-07:00")));

    [Fact]
    public void A_delivery_time_the_spring_change_skips_is_due_once_at_the_first_valid_time_after_it() =>
        Assert.Equal(["2026-03-07T10:30:00Z", "2026-03-08T10:00:00Z", "2026-03-09T09:30:00Z"], EachDue(Schedule(at: "02:30"), "2026-03-06T20:00:00Z", "2026-03-09T20:00:00Z"));

    [Fact]
    public void A_delivery_time_the_autumn_change_repeats_is_due_once_at_its_first_occurrence() =>
        Assert.Equal(["2026-10-31T08:30:00Z", "2026-11-01T08:30:00Z", "2026-11-02T09:30:00Z"], EachDue(Schedule(at: "01:30"), "2026-10-30T20:00:00Z", "2026-11-02T20:00:00Z"));

    [Fact]
    public void Quiet_hours_that_cross_midnight_hold_the_digest_until_they_end()
    {
        var schedule = Schedule(at: "23:00", quietHours: "22:00-07:00");
        var handled = At("2026-06-01T23:00:00-07:00");

        Assert.Null(schedule.Due(handled, At("2026-06-02T23:00:00-07:00")));
        Assert.Null(schedule.Due(handled, At("2026-06-03T06:59:00-07:00")));
        Assert.Equal(At("2026-06-02T23:00:00-07:00"), schedule.Due(handled, At("2026-06-03T07:00:00-07:00")));
    }

    [Fact]
    public void Quiet_hours_inside_one_day_hold_the_digest_until_they_end()
    {
        var schedule = Schedule(at: "12:30", quietHours: "12:00-13:00");
        var handled = At("2026-06-01T12:30:00-07:00");

        Assert.Null(schedule.Due(handled, At("2026-06-02T12:59:00-07:00")));
        Assert.Equal(At("2026-06-02T12:30:00-07:00"), schedule.Due(handled, At("2026-06-02T13:00:00-07:00")));
    }

    [Fact]
    public void Absent_keys_are_nine_oclock_in_the_machines_timezone()
    {
        var schedule = DigestSchedule.From(timezone: null, at: null, quietHours: null, "Europe/Oslo").Value;

        Assert.Equal("Europe/Oslo", schedule.Timezone);
        Assert.Equal(At("2026-06-02T09:00:00+02:00"), schedule.Next(At("2026-06-01T09:00:00+02:00")));
    }

    private static DigestSchedule Schedule(string at, string? quietHours = null) => DigestSchedule.From(LosAngeles, at, quietHours, "UTC").Value;

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    // Every due time between the two instants, asked for every ten minutes as the service would, each handled before the next question.
    private static List<string> EachDue(DigestSchedule schedule, string from, string to)
    {
        var found = new List<string>();
        var handled = At(from);
        for (var now = handled; now <= At(to); now = now.AddMinutes(10))
        {
            if (schedule.Due(handled, now) is { } due)
            {
                found.Add(due.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
                handled = due;
            }
        }

        return found;
    }
}
