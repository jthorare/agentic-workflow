using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>Where Sindri keeps its own files: a session must not be able to write around them.</summary>
internal static partial class SeatbeltPlan
{
    private const string DataVolume = "/System/Volumes/Data";

    // Temp names a session may write, as an entry or a folder above the place.
    [GeneratedRegex("(" + SeatbeltProfile.SharedTemp + "|" + SeatbeltProfile.XcrunDatabase + ")(/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UnusualPlace { get; }

    /// <summary>The state folder, Sindri's home and the run area lie in no folder the session may write; they and the owner's home lie in no shared temp name. Judged where links lead, without case.</summary>
    /// <param name="unrewritten">The plan before <see cref="Rewrite"/>.</param>
    /// <param name="rewritten">The plan after it.</param>
    /// <param name="c">The plan's context.</param>
    /// <param name="realPlace">Resolves every link of a path, or null when it can't.</param>
    /// <returns>SND-LAUNCH-015 for such a place, else null.</returns>
    internal static Error? Places(SandboxPlan unrewritten, SandboxPlan rewritten, PlanContext c, Func<string, string?> realPlace)
    {
        var host = c.Request.Host;
        string[] sindris = [host.StateDir, host.SindriHome, c.RunArea];

        // why: the plan's /tmp is the session's own short folder on macOS, and the worktree stays refused when a read-only Step can't write it
        var folders = unrewritten.Writable.Where(p => !string.Equals(p, "/tmp", StringComparison.Ordinal))
            .Concat(rewritten.Writable)
            .Concat(c.Worktree is { } worktree ? [worktree] : [])
            .SelectMany(p => Spellings(p, realPlace))
            .ToList();
        var unusual = sindris.Append(host.Home).Any(p => realPlace(p) is null)
            || sindris.SelectMany(p => Spellings(p, realPlace)).Any(p => folders.Exists(folder => Within(p, folder)))
            || sindris.Append(host.Home).SelectMany(p => Spellings(p, realPlace)).Any(UnusualPlace.IsMatch);
        return unusual
            ? SandboxRefusal.For(SindriErrors.LaunchUnconfinable, SandboxReasons.UnprotectedPlace, "the sandbox can't protect this place: choose another place for Sindri's home and state folder (AW_SINDRI_HOME, AW_STATE_DIR)")
            : null;
    }

    // A path as written and as its links lead, both in the form the Mac's sandbox judges.
    private static IEnumerable<string> Spellings(string path, Func<string, string?> realPlace) => [Judged(path), Judged(realPlace(path) ?? path)];

    private static string Judged(string path)
    {
        var plain = path.StartsWith(DataVolume + "/", StringComparison.OrdinalIgnoreCase) ? path[DataVolume.Length..] : path;
        return Array.Exists(["/tmp", "/var", "/etc"], top => Within(plain, top)) ? "/private" + plain : plain;
    }

    private static bool Within(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
}
