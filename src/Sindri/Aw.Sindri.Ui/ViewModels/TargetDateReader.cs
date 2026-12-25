using System.Globalization;
using Aw.Kernel.Dates;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Reads a typed date box through <see cref="DueWords"/> (#3244): empty is valid, a date formats as "Sat 5 Dec 2026" and yyyy-MM-dd, anything else is an error.</summary>
internal static class TargetDateReader
{
    private static readonly TargetDateReading _empty = new(Date: null, Iso: null, string.Empty, string.Empty);

    /// <summary>Reads <paramref name="text"/> against <paramref name="today"/>.</summary>
    /// <param name="text">What was typed in the box.</param>
    /// <param name="today">The local date today.</param>
    /// <returns>The parsed date and preview, or the error sentence.</returns>
    internal static TargetDateReading Read(string? text, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return _empty;
        }

        var read = DueWords.Resolve(text.Trim(), today);
        if (read.IsError)
        {
            return new TargetDateReading(Date: null, Iso: null, string.Empty, read.Error.Message);
        }

        var day = read.Value;
        return new TargetDateReading(
            day,
            day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            day.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture),
            string.Empty);
    }
}
