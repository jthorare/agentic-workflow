using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Hooks.Infrastructure;

internal static class ImagePathCollector
{
    internal static IReadOnlyList<string> Collect(HookState state, HooksSettings settings, string hook, string cwd, string text)
    {
        var candidates = Regex.Matches(text, @"/[^\s""`<>()|,;]+\.(png|jpe?g)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(200));
        return Collect(state, settings, hook, cwd, candidates.Select(m => m.Value));
    }

    internal static IReadOnlyList<string> Collect(HookState state, HooksSettings settings, string hook, string cwd, IEnumerable<string> paths)
    {
        if (Root(state, cwd) is not { } root)
        {
            return [];
        }

        var images = new List<string>();
        var dropped = 0;
        long size = 0;
        foreach (var value in paths.Reverse().Distinct(StringComparer.Ordinal))
        {
            if (!File.Exists(value) || value.Contains("/../", StringComparison.Ordinal))
            {
                continue;
            }

            var path = state.Physical(value);
            if (!path.StartsWith(root, StringComparison.Ordinal) || !SafeRegularFile.TryGetRegularFileSize(path, out var length)
                || images.Count >= 4 || size + length > 4194304) { dropped++; continue; }
            images.Add(value);   // as the text named it
            size += length;
        }
        LogDrops(state, settings, hook, images.Count, dropped);
        return images;
    }

    private static void LogDrops(HookState state, HooksSettings settings, string hook, int sent, int dropped)
    {
        var probe = settings.ResolveEnvOrStateSubdir("AW_PROBE_DIR", "probe");
        if (dropped > 0 && Directory.Exists(probe))
        {
            _ = state.Append(probe + "/image-paths.jsonl", string.Create(CultureInfo.InvariantCulture, $$$"""{"event":"image-paths","input":{"hook":"{{{hook}}}","sent":{{{sent}}},"dropped":{{{dropped}}}}}"""));
        }

    }

    private static string? Root(HookState state, string cwd)
    {
        var dir = new DirectoryInfo(state.Physical(cwd));
        while (dir != null && !state.Exists(dir.FullName + "/.git"))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            return null;
        }

        return state.Physical(dir.FullName) + "/";
    }
}
