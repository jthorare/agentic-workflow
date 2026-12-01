using Aw.Kernel;

namespace Aw.Sindri.Core.Home;

/// <summary>The snooze picker's time rules (home spec §5.3): the four presets and the typed text, worked out in the owner's local zone.</summary>
public static class HomeSnoozeWhen
{
    /// <summary>The longest snooze in days (spec §5.3, code SND-HOME-008).</summary>
    public const int MaxDays = 365;

    /// <summary>Reads typed text such as <c>fri 14:00</c>, <c>nov 20</c> or <c>in 2h</c>.</summary>
    /// <param name="text">What the owner typed.</param>
    /// <param name="clock">The clock; its local zone is the owner's zone.</param>
    /// <returns>The instant, SND-HOME-007 when the text can't be read, or SND-HOME-008 when the time is past or over 365 days away.</returns>
    public static Result<DateTimeOffset> Parse(string text, TimeProvider clock) =>
        new Error("SND-HOME-000", ErrorKind.Invalid, "Not supported yet.");

    /// <summary>Works out a preset: <c>later-today</c>, <c>tomorrow</c>, <c>monday</c> or <c>next-week</c>.</summary>
    /// <param name="key">The preset key.</param>
    /// <param name="clock">The clock; its local zone is the owner's zone.</param>
    /// <returns>The instant, or SND-HOME-007 for an unknown key.</returns>
    public static Result<DateTimeOffset> Preset(string key, TimeProvider clock) =>
        new Error("SND-HOME-000", ErrorKind.Invalid, "Not supported yet.");
}
