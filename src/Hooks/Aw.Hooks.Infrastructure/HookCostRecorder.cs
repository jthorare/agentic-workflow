using System.Globalization;
using System.Text;
using Aw.Hooks.Core.Ids;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Records per-call hook cost metrics under '$AW_STATE_DIR/hook-costs/&lt;sid&gt;.jsonl' (schema v1),
/// consuming 'hook-costs/wd/&lt;call&gt;' markers, enforcing '.full' size caps, and running 14-day retention sweeps.
/// </summary>
internal sealed class HookCostRecorder(HooksSettings settings, TimeProvider clock) : IHookCostRecorder
{
    private const int RetentionDays = 14;

    private readonly HooksSettings _settings = settings;
    private readonly TimeProvider _clock = clock;

    public string? CreateCallTag(SafeId? sessionId)
    {
        if (_settings.CostsDisabled)
        {
            return null;
        }

        var sidName = sessionId is { } id ? id.Value : "_nosid";
        return HookBudgetPolicy.FormatCallTag(sidName, Environment.ProcessId, _clock.GetUtcNow());
    }

    public void Record(HookCostEntry entry)
    {
        try
        {
            RecordCore(entry);
        }
        catch (Exception)
        {
            return;
        }
    }

    private void RecordCore(HookCostEntry entry)
    {
        if (_settings.CostsDisabled)
        {
            return;
        }

        var costsDir = _settings.HookCostsDirectory();
        if (string.IsNullOrEmpty(costsDir))
        {
            return;
        }

        var fileName = entry.SessionId is { } id ? id.Value : "_nosid";
        var filePath = Path.Combine(costsDir, fileName + ".jsonl");
        var fullMarker = filePath + ".full";

        var validCall = HookBudgetPolicy.IsValidCallTag(entry.CallTag) ? entry.CallTag : null;
        var watchdogKilled = ConsumeWatchdogMarker(costsDir, validCall, entry.Skipped);
        if (File.Exists(fullMarker) || !EnsureCostsDirectory(costsDir))
        {
            return;
        }

        var nowUtc = _clock.GetUtcNow();
        var line = BuildLogLine(entry, validCall, watchdogKilled, nowUtc);
        if (!SafeRegularFile.AppendLine(filePath, HookJsonEngine.SerializeCostLine(line)))
        {
            return;
        }

        MaybeMarkFull(filePath, fullMarker);
        MaybeSweepOldFiles(costsDir, entry.EventName, nowUtc);
    }

    private HookCostLogLine BuildLogLine(HookCostEntry entry, string? validCall, bool watchdogKilled, DateTimeOffset nowUtc)
    {
        var stripped = entry.Hook.StartsWith("aw:", StringComparison.Ordinal) ? entry.Hook[3..] : entry.Hook;
        var cleanHook = FailOpenCauses.SanitizeToken(stripped, 64, "unknown");
        var cleanProvider = FailOpenCauses.SanitizeToken(ProviderKindNames.ToWireName(entry.Provider), 16, "claude");
        var cleanEvent = CleanOptionalToken(entry.EventName, 64);

        return new HookCostLogLine
        {
            Version = 1,
            Timestamp = nowUtc.ToUnixTimeSeconds(),
            Hook = cleanHook,
            HookVersion = ReadHookVersion(),
            Provider = cleanProvider,
            Event = cleanEvent,
            SessionId = entry.SessionId?.Value,
            ExitCode = entry.ExitCode is >= 0 and <= 999 ? entry.ExitCode : null,
            ElapsedMicroseconds = NonNegativeOrNull(entry.ElapsedMicroseconds),
            OutputBytes = NonNegativeOrNull(entry.OutputBytes),
            ErrorBytes = NonNegativeOrNull(entry.ErrorBytes),
            Call = validCall,
            Skip = entry.Skipped ? 1 : null,
            Watchdog = watchdogKilled ? 1 : null,
        };
    }

    private static string? CleanOptionalToken(string? raw, int maxLen)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        var cleaned = FailOpenCauses.SanitizeToken(raw, maxLen, string.Empty);
        return string.IsNullOrEmpty(cleaned) ? null : cleaned;
    }

    private static long? NonNegativeOrNull(long? value) => value is >= 0 ? value : null;

    private static bool ConsumeWatchdogMarker(string costsDir, string? validCall, bool skipped)
    {
        if (validCall is null)
        {
            return false;
        }

        var markerPath = Path.Combine(costsDir, "wd", validCall);
        if (!SafeRegularFile.IsRegularExistingFile(markerPath))
        {
            return false;
        }

        TryDeleteFile(markerPath);
        return !skipped;
    }

    private static bool EnsureCostsDirectory(string costsDir) =>
        Directory.Exists(costsDir)
        || (!File.Exists(costsDir) && !SafeRegularFile.IsSymlink(costsDir) && SafeRegularFile.EnsureOwnerDirectory(costsDir));

    private void MaybeMarkFull(string filePath, string fullMarker)
    {
        if (SafeRegularFile.TryGetRegularFileSize(filePath, out var size) && size > _settings.CostMaxBytes)
        {
            _ = SafeRegularFile.TryCreateEmpty(fullMarker);
        }
    }

    private static void MaybeSweepOldFiles(string costsDir, string? eventName, DateTimeOffset nowUtc)
    {
        var day = nowUtc.ToUnixTimeSeconds() / 86_400;
        var stampPath = Path.Combine(costsDir, string.Create(CultureInfo.InvariantCulture, $".swept.{day}"));
        var isSessionStart = string.Equals(eventName, "SessionStart", StringComparison.OrdinalIgnoreCase);
        var needsDaySweep = !File.Exists(stampPath) && !SafeRegularFile.IsSymlink(stampPath);
        if (!isSessionStart && !needsDaySweep)
        {
            return;
        }

        if (needsDaySweep)
        {
            DeleteOldStamps(costsDir);
            _ = SafeRegularFile.TryCreateEmpty(stampPath);
        }

        var cutoff = nowUtc.UtcDateTime.AddDays(-RetentionDays);
        SweepDirectory(costsDir, cutoff, static name => name.EndsWith(".jsonl", StringComparison.Ordinal) || name.EndsWith(".jsonl.full", StringComparison.Ordinal));
        var wdDir = Path.Combine(costsDir, "wd");
        if (Directory.Exists(wdDir) && !SafeRegularFile.IsSymlink(wdDir))
        {
            SweepDirectory(wdDir, cutoff, static _ => true);
        }
    }

    private static void DeleteOldStamps(string costsDir)
    {
        foreach (var file in Directory.EnumerateFiles(costsDir, ".swept.*"))
        {
            TryDeleteFile(file);
        }
    }

    private static void SweepDirectory(string dir, DateTime cutoffUtc, Func<string, bool> match)
    {
        foreach (var file in Directory.EnumerateFiles(dir))
        {
            var name = Path.GetFileName(file);
            if (!match(name) || SafeRegularFile.IsSymlink(file))
            {
                continue;
            }

            if (TryGetLastWriteUtc(file) is { } mtime && mtime < cutoffUtc)
            {
                TryDeleteFile(file);
            }
        }
    }

    private static DateTime? TryGetLastWriteUtc(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
            return;
        }
    }

    private string? ReadHookVersion()
    {
        var hooksDir = _settings.InstalledHooksDirectory();
        if (string.IsNullOrEmpty(hooksDir))
        {
            return null;
        }

        var raw = SafeRegularFile.ReadFirstLineIfRegular(Path.Combine(hooksDir, "lib", "VERSION"));
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        var sb = new StringBuilder(Math.Min(raw.Length, 40));
        foreach (var c in raw)
        {
            if (sb.Length >= 40)
            {
                break;
            }

            if (char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
            {
                _ = sb.Append(c);
            }
        }

        return sb.Length > 0 ? sb.ToString() : null;
    }
}
