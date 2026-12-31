using System.Text.Json.Nodes;

namespace Aw.Hooks.Infrastructure;

internal static class StateRetentionGc
{
    internal static void Run(HooksSettings settings, DateTimeOffset now)
    {
        if (settings.StateRoot() is not { } root)
        {
            return;
        }

        PruneCosts(root, now);
        var fleet = settings.Get("AW_FLEET_DIR") ?? (root + "/fleet");
        if (!SafeRegularFile.IsSymlink(fleet))
        {
            foreach (var name in new[] { "claude-code", "codex", "cursor", "antigravity" })
            {
                PruneFleet(fleet + "/" + name, now);
            }
        }
    }

    internal static void PruneSeen(HooksSettings settings, DateTimeOffset now)
    {
        var home = settings.Get("AW_SINDRI_HOME") ?? (settings.StateRoot() + "/sindri-app");
        foreach (var file in Files(home + "/fix-tasks/seen", "*"))
        {
            if (now.UtcDateTime - file.LastWriteTimeUtc > TimeSpan.FromDays(7))
            {
                SafeRegularFile.TryDelete(file.FullName);
            }
        }
    }

    private static void PruneCosts(string root, DateTimeOffset now)
    {
        long size = 0;
        foreach (var file in Files(root + "/hook-costs", "*.jsonl").OrderByDescending(f => f.LastWriteTimeUtc))
        {
            size += file.Length;
            if (size > 50 * 1024 * 1024 || now.UtcDateTime - file.LastWriteTimeUtc > TimeSpan.FromDays(14))
            {
                SafeRegularFile.TryDelete(file.FullName);
            }
        }
    }

    private static void PruneFleet(string dir, DateTimeOffset now)
    {
        foreach (var f in Files(dir, "*.json"))
        {
            if (now.UtcDateTime - f.LastWriteTimeUtc <= TimeSpan.FromHours(24))
            {
                continue;
            }

            var text = SafeRegularFile.ReadText(f.FullName);
            if (text != null && JsonNode.Parse(text)?["agentPid"] is JsonValue value && value.TryGetValue<int>(out var pid)
                && pid > 1 && Ancestors.Inspect(pid) == null && !OperatingSystem.IsWindows())
            {
                SafeRegularFile.TryDelete(f.FullName);
            }
        }
    }

    private static IEnumerable<FileInfo> Files(string dir, string pattern)
        => Directory.Exists(dir) && !SafeRegularFile.IsSymlink(dir)
            ? new DirectoryInfo(dir).EnumerateFiles(pattern).Take(4096).Where(f => f.LinkTarget == null) : [];
}
