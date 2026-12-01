namespace Aw.Sindri.Core.Notes;

/// <summary>The day links of a daily note (notes page spec §4.2): the previous and next day that has a note.</summary>
public static class NoteDailyDays
{
    /// <summary>Finds the latest day before <paramref name="day"/>.</summary>
    /// <param name="existing">The days that have a daily note.</param>
    /// <param name="day">The day on the page.</param>
    /// <returns>The day, or null when no earlier day has a note.</returns>
    public static DateOnly? Previous(IEnumerable<DateOnly> existing, DateOnly day) =>
        existing.Where(d => d < day).Select(d => (DateOnly?)d).Max();

    /// <summary>Finds the earliest day after <paramref name="day"/>.</summary>
    /// <param name="existing">The days that have a daily note.</param>
    /// <param name="day">The day on the page.</param>
    /// <returns>The day, or null when no later day has a note.</returns>
    public static DateOnly? Next(IEnumerable<DateOnly> existing, DateOnly day) =>
        existing.Where(d => d > day).Select(d => (DateOnly?)d).Min();
}
