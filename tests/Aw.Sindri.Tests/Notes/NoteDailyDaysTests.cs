using System.Globalization;
using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteDailyDaysTests
{
    private static readonly DateOnly[] _days = [new(2026, 11, 13), new(2026, 11, 9), new(2026, 11, 11), new(2026, 11, 12)];

    [Fact, Trait("Lane", "unit")]
    public void Previous_is_the_latest_earlier_day_with_a_note()
    {
        var previous = NoteDailyDays.Previous(_days, new DateOnly(2026, 11, 12));

        Assert.True(previous == new DateOnly(2026, 11, 11), $"previous was {previous?.ToString(CultureInfo.InvariantCulture)} (Part of #3035)");
    }

    [Fact, Trait("Lane", "unit")]
    public void Next_is_the_earliest_later_day_with_a_note()
    {
        var next = NoteDailyDays.Next(_days, new DateOnly(2026, 11, 11));

        Assert.True(next == new DateOnly(2026, 11, 12), $"next was {next?.ToString(CultureInfo.InvariantCulture)} (Part of #3035)");
    }

    [Fact, Trait("Lane", "unit")]
    public void No_day_on_that_side_gives_null()
    {
        Assert.True(
            NoteDailyDays.Previous(_days, new DateOnly(2026, 11, 9)) is null && NoteDailyDays.Next(_days, new DateOnly(2026, 11, 13)) is null,
            "an end of the list gave a day (Part of #3035)");
    }
}
