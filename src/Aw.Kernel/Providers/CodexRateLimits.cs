using System.Globalization;
using System.Text.Json;

namespace Aw.Kernel.Providers;

/// <summary>Reads Codex's usage windows from the end of a rollout file.</summary>
public static class CodexRateLimits
{
    private const long MaxEpochSeconds = 253402300799;   // 9999-12-31, the last second DateTimeOffset holds
    private const string Marker = "\"rate_limits\"";
    private static readonly string[] _windowNames = ["primary", "secondary"];

    /// <summary>Finds the last rate_limits snapshot.</summary>
    /// <param name="lines">The rollout's last lines, oldest first.</param>
    /// <param name="now">The current time; a window whose reset time has passed counts as unused.</param>
    /// <returns>The signal, or null when no line carries one.</returns>
    public static ProviderSignal? Read(IReadOnlyList<string> lines, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(lines);
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].Contains(Marker, StringComparison.Ordinal) && Snapshot(lines[i], now) is { } signal)
            {
                return signal;
            }
        }

        return null;
    }

    private static ProviderSignal? Snapshot(string line, DateTimeOffset now)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            if (Child(Child(document.RootElement, "payload"), "rate_limits") is not { } limits)
            {
                return null;
            }

            var named = _windowNames.Select(name => (Name: name, Window: Window(Child(limits, name), now))).Where(static w => w.Window is not null).ToList();
            var windows = named.Select(static w => w.Window!).ToList();   // why: filtered to non-null on the line above
            var reached = limits.TryGetProperty("rate_limit_reached_type", out var type) && type.ValueKind != JsonValueKind.Null && StillReached(type, named, now);
            return new ProviderSignal(windows, reached || windows.Exists(static w => w.UsedPct >= 100)) { ObservedAt = Time(document.RootElement) };
        }
        catch (Exception exception) when (exception is JsonException or ArgumentOutOfRangeException or OverflowException or InvalidOperationException)
        {
            return null;
        }
    }

    private static DateTimeOffset? Time(JsonElement line) =>
        line.TryGetProperty("timestamp", out var at) && at.ValueKind == JsonValueKind.String && at.TryGetDateTimeOffset(out var value) ? value : null;

    // A reached type means a limit only while the window it names has not reset; one that names no window is dropped once any window has.
    private static bool StillReached(JsonElement type, List<(string Name, ProviderWindow? Window)> named, DateTimeOffset now)
    {
        bool Expired(ProviderWindow? w) => w?.ResetsAt is { } at && at <= now;
        var text = type.ValueKind == JsonValueKind.String ? type.GetString() : null;
        var match = named.Find(w => string.Equals(w.Name, text, StringComparison.Ordinal));
        return match.Window is not null ? !Expired(match.Window) : !named.Exists(w => Expired(w.Window));
    }

    private static JsonElement? Child(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } element && element.TryGetProperty(name, out var child) && child.ValueKind == JsonValueKind.Object ? child : null;

    // No figure for a window with a used share that is not a number, or a reset time that is not seconds since the epoch (milliseconds, say).
    private static ProviderWindow? Window(JsonElement? window, DateTimeOffset now)
    {
        if (window is not { } element || Number(element, "used_percent") is not { } used)
        {
            return null;
        }

        DateTimeOffset? resets = null;
        if (Number(element, "resets_at") is { } seconds)
        {
            if (seconds is < 0 or > MaxEpochSeconds)
            {
                return null;
            }

            resets = DateTimeOffset.FromUnixTimeSeconds((long)seconds);
        }

        var expired = resets is { } at && at <= now;
        return new ProviderWindow(Name((int)Math.Clamp(Number(element, "window_minutes") ?? 0, 0, int.MaxValue)), expired ? 0 : used, resets);
    }

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    private static string Name(int minutes) =>
        minutes switch
        {
            300 => "5h",
            10080 => "weekly",
            > 0 when minutes % 60 == 0 => string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}h"),
            > 0 => string.Create(CultureInfo.InvariantCulture, $"{minutes}m"),
            _ => "window",
        };
}
