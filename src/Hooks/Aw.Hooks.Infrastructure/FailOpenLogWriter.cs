using System.Globalization;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Writes allowlisted zero-payload fail-open rows to '${AW_LOG_DIR:-$AW_STATE_DIR/logs}/failopen.log'
/// with '0600' mode, symlink/FIFO refusal, locked 'AW_FAILOPEN_MAX_BYTES' '.1' rotation,
/// and watchdog markers under 'hook-costs/wd/&lt;call&gt;'. Never throws.
/// </summary>
internal sealed class FailOpenLogWriter(HooksSettings settings, TimeProvider clock) : IFailOpenLogWriter
{
    private readonly HooksSettings _settings = settings;
    private readonly TimeProvider _clock = clock;

    public void Write(FailOpenRecord record)
    {
        try
        {
            var cause = FailOpenCauses.Sanitize(record.Cause);
            if (string.Equals(cause, FailOpenCauses.Timeout, StringComparison.Ordinal))
            {
                WriteWatchdogMarker(record.CallTag);
            }

            var logDir = _settings.LogDirectory();
            if (string.IsNullOrEmpty(logDir) || !SafeRegularFile.EnsureOwnerDirectory(logDir))
            {
                return;
            }

            var logPath = Path.Combine(logDir, "failopen.log");
            RotateIfNeeded(logPath);

            var line = new FailOpenLogLine(
                Ts: _clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                Event: "HOOK-FAILOPEN",
                Hook: FailOpenCauses.SanitizeToken(record.Hook, 80, FailOpenCauses.Unknown),
                Cause: cause,
                Provider: FailOpenCauses.SanitizeToken(ProviderKindNames.ToWireName(record.Provider), 32, "claude"));

            _ = SafeRegularFile.AppendLine(logPath, HookJsonEngine.SerializeFailOpenLine(line));
        }
        catch (Exception)
        {
            return;
        }
    }

    private void RotateIfNeeded(string logPath)
    {
        var maxBytes = _settings.FailOpenMaxBytes;
        if (!SafeRegularFile.TryGetRegularFileSize(logPath, out var size) || size <= maxBytes)
        {
            return;
        }

        var lockFile = logPath + ".rotating.lock";
        ReclaimStaleLock(lockFile);
        if (!TryAcquireLockFile(lockFile))
        {
            return;
        }

        try
        {
            var rotated = logPath + ".1";
            var targetSafe = !File.Exists(rotated) && !Directory.Exists(rotated) && !SafeRegularFile.IsSymlink(rotated);
            if (!targetSafe)
            {
                targetSafe = SafeRegularFile.IsRegularExistingFile(rotated);
            }

            if (targetSafe && SafeRegularFile.TryGetRegularFileSize(logPath, out var recheck) && recheck > maxBytes)
            {
                try
                {
                    File.Move(logPath, rotated, overwrite: true);
                }
                catch (FileNotFoundException)
                {
                    // Another process rotated the file first; caller still appends the new line.
                }
            }
        }
        finally
        {
            TryRemoveLockFile(lockFile);
        }
    }

    private void WriteWatchdogMarker(string? callTag)
    {
        var effectiveCall = callTag ?? _settings.Get("AW_HOOK_CALL");
        if (effectiveCall is null || !HookBudgetPolicy.IsValidCallTag(effectiveCall))
        {
            return;
        }

        var costsDir = _settings.HookCostsDirectory();
        if (string.IsNullOrEmpty(costsDir))
        {
            return;
        }

        var colonIndex = effectiveCall.IndexOf(':', StringComparison.Ordinal);
        var sid = effectiveCall[..colonIndex];
        if (File.Exists(Path.Combine(costsDir, sid + ".jsonl.full")))
        {
            return;
        }

        if (!Directory.Exists(costsDir) && (File.Exists(costsDir) || SafeRegularFile.IsSymlink(costsDir)))
        {
            return;
        }

        var wdDir = Path.Combine(costsDir, "wd");
        if (!SafeRegularFile.EnsureOwnerDirectory(wdDir))
        {
            return;
        }

        _ = SafeRegularFile.TryCreateEmpty(Path.Combine(wdDir, effectiveCall));
    }

    private void ReclaimStaleLock(string lockFile)
    {
        if (!File.Exists(lockFile) || SafeRegularFile.IsSymlink(lockFile))
        {
            return;
        }

        try
        {
            var modifiedUtc = new DateTimeOffset(File.GetLastWriteTimeUtc(lockFile), TimeSpan.Zero);
            var age = _clock.GetUtcNow() - modifiedUtc;
            if (age > TimeSpan.FromMinutes(1))
            {
                File.Delete(lockFile);
            }
        }
        catch (Exception)
        {
            return;
        }
    }

    private static bool TryAcquireLockFile(string lockFile)
    {
        try
        {
            using var stream = SafeRegularFile.CreateNewOwnerOnly(lockFile, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void TryRemoveLockFile(string lockFile)
    {
        try
        {
            File.Delete(lockFile);
        }
        catch (Exception)
        {
            return;
        }
    }
}
