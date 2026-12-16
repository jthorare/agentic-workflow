using System.Text.Json.Serialization;
using Aw.Meta.Core.Watch;

namespace Aw.Meta.Core.Config;

/// <summary>How long each lane may sit idle before the watch reports it and the meta owes it a nudge (#4913); every field is optional.</summary>
public sealed record IdleConfig
{
    /// <summary>The value that lets a lane sit idle without a limit.</summary>
    public const string Off = "off";

    /// <summary>Creates an idle config.</summary>
    /// <param name="default">The limit of a lane <paramref name="lanes"/> does not name: a duration such as "20m", "1h" or "90s", or "off".</param>
    /// <param name="lanes">A limit per lane name, in the same form.</param>
    /// <param name="escalateAfter">How many LANE IDLE reports in a row, with no work seen between them, open an owner-queue item.</param>
    /// <param name="remote">The lanes that run outside this box's team tmux socket (a session on another machine): their state comes from the session listing, not a pane.</param>
    [JsonConstructor]
    public IdleConfig(string? @default = null, IReadOnlyDictionary<string, string>? lanes = null, int escalateAfter = 2, IReadOnlyList<string>? remote = null)
    {
        Default = @default ?? "20m";
        Lanes = lanes ?? new Dictionary<string, string>(StringComparer.Ordinal);
        EscalateAfter = escalateAfter;
        Remote = remote ?? [];
    }

    /// <summary>The limit of a lane <see cref="Lanes"/> does not name.</summary>
    public string Default { get; init; }

    /// <summary>A limit per lane name.</summary>
    public IReadOnlyDictionary<string, string> Lanes { get; init; }

    /// <summary>How many LANE IDLE reports in a row open an owner-queue item.</summary>
    public int EscalateAfter { get; init; }

    /// <summary>The lanes that run outside this box's team tmux socket.</summary>
    public IReadOnlyList<string> Remote { get; init; }

    /// <summary>A lane's limit.</summary>
    /// <param name="lane">The lane name.</param>
    /// <returns>The limit; null when the lane may sit ("off") or its value is not a duration (load refuses that).</returns>
    public TimeSpan? Limit(string lane)
    {
        var text = Lanes.FirstOrDefault(l => string.Equals(l.Key, lane, StringComparison.OrdinalIgnoreCase)).Value ?? Default;
        return Parse(text, out var limit) ? limit : null;
    }

    /// <summary>Whether the lane runs outside this box's team tmux socket.</summary>
    /// <param name="lane">The lane name.</param>
    /// <returns>True for a remote lane.</returns>
    public bool IsRemote(string lane) => Remote.Contains(lane, StringComparer.OrdinalIgnoreCase);

    /// <summary>The first bad value, for the load check (AW-META-003).</summary>
    /// <param name="teamLanes">The team's lanes.</param>
    /// <returns>What is wrong, or null.</returns>
    internal string? Problem(IReadOnlyList<string> teamLanes)
    {
        if (!Valid(Default))
        {
            return Bad("idle.default", Default);
        }

        foreach (var (lane, value) in Lanes)
        {
            if (!teamLanes.Contains(lane, StringComparer.OrdinalIgnoreCase))
            {
                return $"idle.lanes names '{lane}', which is not a lane of the team";
            }

            if (!Valid(value))
            {
                return Bad($"idle.lanes.{lane}", value);
            }
        }

        if (Remote.FirstOrDefault(l => !teamLanes.Contains(l, StringComparer.OrdinalIgnoreCase)) is { } stranger)
        {
            return $"idle.remote names '{stranger}', which is not a lane of the team";
        }

        return EscalateAfter < 1 ? $"idle.escalateAfter must be 1 or more, not {EscalateAfter.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : null;
    }

    private static bool Valid(string? text) => text is not null && (string.Equals(text, Off, StringComparison.Ordinal) || WatchDuration.TryParse(text, out _));

    // "off" reads as no limit, like a value that is not a duration.
    private static bool Parse(string text, out TimeSpan limit)
    {
        limit = default;
        return !string.Equals(text, Off, StringComparison.Ordinal) && WatchDuration.TryParse(text, out limit);
    }

    private static string Bad(string key, string? value) => $"{key} must be a duration such as \"20m\", \"1h\" or \"90s\", or \"{Off}\", not '{value}'";
}
