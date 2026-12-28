using System.Globalization;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Says a time the way the phone does: in its zone, and with its 12 or 24 hour clock.</summary>
internal sealed record PhoneTime(DateTimeOffset Now, TimeZoneInfo Zone, bool TwentyFour)
{
    /// <summary>A time that has been: the day only when it isn't today.</summary>
    internal string Past(DateTimeOffset at)
    {
        var local = Local(at);
        var day = DaysAhead(local) switch
        {
            0 => string.Empty,
            -1 => "yesterday ",
            _ => Text(local, "MMM d") + " ",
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
            _ => Text(local, "MMM d"),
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
        var day = DaysAhead(local) == 0 ? string.Empty : Text(local, "MMM d") + " ";
        return "Reset " + day + "at " + Clock(local) + ".";
    }

    private DateTimeOffset Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Zone);

    private int DaysAhead(DateTimeOffset local) => DateOnly.FromDateTime(local.DateTime).DayNumber - DateOnly.FromDateTime(Local(Now).DateTime).DayNumber;

    private string Clock(DateTimeOffset local) => Text(local, TwentyFour ? "HH:mm" : "h:mm tt");

    private static string Text(DateTimeOffset local, string format) => local.ToString(format, CultureInfo.InvariantCulture);
}
