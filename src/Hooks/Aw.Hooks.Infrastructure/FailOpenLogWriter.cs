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
            if (IgnoreInput(record))
            {
                return;
            }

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

    // Standalone hooks that exit before reading stdin must not report a parse failure.
    private bool IgnoreInput(FailOpenRecord record)
    {
        if (!string.Equals(record.Cause, FailOpenCauses.EmptyInput, StringComparison.Ordinal)
            && !string.Equals(record.Cause, FailOpenCauses.InputUnparsable, StringComparison.Ordinal))
        {
            return false;
        }

        var inLane = !string.IsNullOrEmpty(_settings.Get("AW_META_TEAM")) && !string.IsNullOrEmpty(_settings.Get("AW_META_LANE"));
        return record.Hook switch
        {
            "sindri-tasks" => true,
            "meta-board-line" or "meta-lane-gate" => !inLane,
            "session-id-report" => !inLane && string.IsNullOrEmpty(_settings.Get("AW_SINDRI_LAUNCH")),
            _ => false,
        };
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
        using var lockStream = TryAcquireLockFile(lockFile);
        if (lockStream is null)
        {
            return;
        }

        try
        {
            TryMoveRotatedLog(logPath, maxBytes);
        }
        finally
        {
            ReleaseLockFile(lockStream, lockFile);
        }
    }

    private static void TryMoveRotatedLog(string logPath, long maxBytes)
    {
        var rotated = logPath + ".1";
        var targetSafe = (!File.Exists(rotated) && !Directory.Exists(rotated) && !SafeRegularFile.IsSymlink(rotated))
            || SafeRegularFile.IsRegularExistingFile(rotated);
        if (!targetSafe || !SafeRegularFile.TryGetRegularFileSize(logPath, out var recheck) || recheck <= maxBytes)
        {
            return;
        }

        try
        {
            File.Move(logPath, rotated, overwrite: true);
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
    }

    private static void ReleaseLockFile(FileStream lockStream, string lockFile)
    {
        if (OperatingSystem.IsWindows())
        {
            lockStream.Dispose();
            SafeRegularFile.TryDelete(lockFile);
            return;
        }

        SafeRegularFile.TryDelete(lockFile);
        lockStream.Dispose();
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
            if (!IsStaleLockFile(lockFile))
            {
                return;
            }

            // Probe exclusive ownership before unlinking so a live holder's lock is never deleted.
            using var probe = new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            if (!IsStaleLockFile(lockFile))
            {
                return;
            }

            if (OperatingSystem.IsWindows())
            {
                probe.Dispose();
                File.Delete(lockFile);
            }
            else
            {
                File.Delete(lockFile);
            }
        }
        catch (Exception)
        {
            return;
        }
    }

    private bool IsStaleLockFile(string lockFile)
    {
        if (!File.Exists(lockFile) || SafeRegularFile.IsSymlink(lockFile))
        {
            return false;
        }

        var modifiedUtc = new DateTimeOffset(File.GetLastWriteTimeUtc(lockFile), TimeSpan.Zero);
        return _clock.GetUtcNow() - modifiedUtc > TimeSpan.FromMinutes(1);
    }

    private static FileStream? TryAcquireLockFile(string lockFile)
    {
        try
        {
            return SafeRegularFile.CreateNewOwnerOnly(lockFile, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
