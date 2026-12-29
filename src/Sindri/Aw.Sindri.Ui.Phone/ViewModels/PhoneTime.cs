using System.Globalization;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Says a time the way the phone does: in its zone, with its 12 or 24 hour clock, and with the day and the month in its region's order. A date from another year says its year.</summary>
internal sealed record PhoneTime(DateTimeOffset Now, TimeZoneInfo Zone, bool TwentyFour, bool DayFirst = false)
{
    /// <summary>The way to say a time now. The settings are read at each call, so a change of them counts from the next one.</summary>
    /// <param name="clock">The app's clock. One without a phone says 24 hours and the month first.</param>
    internal static PhoneTime Of(TimeProvider clock)
    {
        var phone = (clock as PhoneClock)?.System;
        return new(clock.GetUtcNow(), clock.LocalTimeZone, phone?.Uses24HourClock ?? true, phone?.DayBeforeMonth ?? false);
    }

    /// <summary>A time with its day, also when that is today.</summary>
    internal string Dated(DateTimeOffset at)
    {
        var local = Local(at);
        return Date(local) + ", " + Clock(local);
    }

    /// <summary>A time that has been: the day only when it isn't today.</summary>
    internal string Past(DateTimeOffset at)
    {
        var local = Local(at);
        var day = DaysAhead(local) switch
        {
            0 => string.Empty,
            -1 => "yesterday ",
            _ => Date(local) + " ",
        };
        return day + Clock(local);
    }

    /// <summary>A reset that is to come, such as "today at 6:00 PM".</summary>
    internal string Coming(DateTimeOffset at)
    {
        var local = Local(at);
        // why: a week away falls on today's weekday, so from there on it is a date
        var day = DaysAhead(local) switch
        {
            0 => "today",
            1 => "tomorrow",
            < 7 => Text(local, "ddd"),
            _ => Date(local),
        };
        return day + " at " + Clock(local);
    }

    /// <summary>The line for a reset that has passed since the figure was read.</summary>
    internal string Passed(DateTimeOffset at) => Gone(at) + " Not read since.";

    /// <summary>A lane's reset, to come or passed. A lane is read every minute, so one that is listed past its reset has not gone on.</summary>
    internal string Resets(DateTimeOffset at) => at <= Now ? Gone(at) + " Not resumed yet." : "Resets " + Coming(at);

    private string Gone(DateTimeOffset at)
    {
        var local = Local(at);
        var day = DaysAhead(local) == 0 ? string.Empty : Date(local) + " ";
        return "Reset " + day + "at " + Clock(local) + ".";
    }

    private DateTimeOffset Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Zone);

    private int DaysAhead(DateTimeOffset local) => DateOnly.FromDateTime(local.DateTime).DayNumber - DateOnly.FromDateTime(Local(Now).DateTime).DayNumber;

    private string Date(DateTimeOffset local)
    {
        var day = DayFirst ? "d MMM" : "MMM d";
        var year = DayFirst ? " yyyy" : ", yyyy";
        return Text(local, local.Year == Local(Now).Year ? day : day + year);
    }

    // why: the space doesn't break, so that "PM" never stands alone on the next line
    private string Clock(DateTimeOffset local) => Text(local, TwentyFour ? "HH:mm" : "h:mm\u00a0tt");

    private static string Text(DateTimeOffset local, string format) => local.ToString(format, CultureInfo.InvariantCulture);
}
