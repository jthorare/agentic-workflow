namespace Aw.Context.Core.Map;

/// <summary>What the purge removes (spec §6.2, Phase 3): exports after 14 days, retained versions beyond the newest 10.</summary>
public static class MapRetention
{
    /// <summary>How long an export is kept.</summary>
    public static TimeSpan ExportLifetime { get; } = TimeSpan.FromDays(14);

    /// <summary>How many retained versions are kept.</summary>
    public const int RetainedVersions = 10;

    /// <summary>The exports past their lifetime.</summary>
    /// <param name="files">The exports folder's files.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The expired files.</returns>
    public static IReadOnlyList<ExportedFile> ExpiredExports(IReadOnlyList<ExportedFile> files, DateTimeOffset now) =>
        [.. files.Where(f => now - f.Written > ExportLifetime)];

    /// <summary>How far back a backtest can read a map version: the eval cache and report lifetime.</summary>
    public static TimeSpan EvalWindow { get; } = TimeSpan.FromDays(90);

    /// <summary>
    /// Retained versions to delete beyond the newest <see cref="RetainedVersions"/> (#7277).
    /// Keeps the current version and the newest <see cref="RetainedVersions"/> retained versions, then walks older
    /// versions newest-to-oldest inside <see cref="EvalWindow"/> (90 days), keeping at most one surplus version per
    /// UTC day not already covered by a kept version. Any surplus version whose successor predates
    /// <paramref name="now"/> minus <see cref="EvalWindow"/> is deleted so at most the single boundary version active
    /// across the window start can stay from before the window.
    /// </summary>
    /// <param name="versions">Every version.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The versions to delete.</returns>
    public static IReadOnlyList<int> ExcessVersions(IReadOnlyList<MapVersion> versions, DateTimeOffset now)
    {
        var readable = versions.Where(static v => v.Status is MapVersionStatus.Current or MapVersionStatus.Retained).OrderBy(static v => v.Number).ToList();
        var windowStart = now - EvalWindow;
        var kept = readable.Where(static v => v.Status == MapVersionStatus.Current)
            .Concat(readable.Where(static v => v.Status == MapVersionStatus.Retained).OrderByDescending(static v => v.Number).Take(RetainedVersions))
            .Select(static v => v.Number)
            .ToHashSet();
        var keptDays = readable.Where(v => kept.Contains(v.Number))
            .Select(static v => DateOnly.FromDateTime(v.Created.UtcDateTime))
            .ToHashSet();
        var excess = new List<int>();
        for (var i = readable.Count - 1; i >= 0; i--)
        {
            var version = readable[i];
            if (kept.Contains(version.Number))
            {
                continue;
            }

            var next = i + 1 < readable.Count ? readable[i + 1] : null;
            var inWindow = next is not null && next.Created >= windowStart;
            var boundary = version.Created < windowStart && next is not null && next.Created > windowStart;
            if (!inWindow || (!boundary && !keptDays.Add(DateOnly.FromDateTime(version.Created.UtcDateTime))))
            {
                excess.Add(version.Number);
            }
        }

        excess.Reverse();
        return excess;
    }
}
