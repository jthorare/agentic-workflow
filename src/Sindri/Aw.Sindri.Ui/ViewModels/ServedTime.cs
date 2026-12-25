using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>A served sentence names a time as UTC "HH:mm" after a lead; the app says the same instant in its own time zone.</summary>
internal static class ServedTime
{
    /// <summary>The sentence with the time after <paramref name="lead"/> in <paramref name="zone"/>; as served when no instant came with it.</summary>
    /// <param name="text">The served sentence.</param>
    /// <param name="lead">The words right before the time.</param>
    /// <param name="at">The instant the time stands for.</param>
    /// <param name="zone">The app's time zone.</param>
    /// <returns>The sentence.</returns>
    internal static string Local(string text, string lead, DateTimeOffset? at, TimeZoneInfo zone) => at is { } instant
        ? text.Replace(lead + Clock(instant.ToUniversalTime()), lead + Clock(TimeZoneInfo.ConvertTime(instant, zone)), StringComparison.Ordinal)
        : text;

    private static string Clock(DateTimeOffset at) => at.ToString("HH:mm", CultureInfo.InvariantCulture);
}
