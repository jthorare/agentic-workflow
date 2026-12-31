using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Sandbox;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The disk side of <see cref="ILaunchFiles"/> (API spec §8.1, launcher L-9): the secret hashes under <c lang="text">launch/secrets/</c> and the flat files under <c lang="text">launches/</c>.</summary>
/// <param name="options">Where the files live.</param>
/// <param name="seams">What the sweep of a dead launch's sandbox files asks of the box (SB-9c); null is this box.</param>
/// <param name="waits">The jobs that wait for a build slot, as 'heavy' records them; null reads only the launch's own wait file.</param>
/// <param name="clock">The time a job is seen waiting at; null is the system's.</param>
internal sealed partial class LaunchFileStore(LauncherOptions options, StaleSweepSeams? seams = null, ISlotWaits? waits = null, TimeProvider? clock = null) : ILaunchFiles
{
    public Result<Unit> Verify(LaunchId launch, LaunchSecret secret) => Matches(LaunchSecrets.PathFor(options.SecretsDirectory, launch), secret)
        ? Unit.Value
        : SindriErrors.AuthLaunchSecret.With("the launch secret doesn't match an open launch");

    private static bool Matches(string path, LaunchSecret secret)
    {
        if (string.IsNullOrEmpty(secret.Value))
        {
            return false;
        }

        try
        {
            return File.Exists(path)
                && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(File.ReadAllText(path).Trim()), Encoding.UTF8.GetBytes(LaunchSecrets.Hash(secret.Value)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // why: Claude Code's settings file of a launch always carries the Stop hook; other agents keep today's answer
    public bool ReportsTurnEnds(LaunchId launch) => StepPolicyFile.Hooked(options.PolicyDirectory, launch);

    public DateTimeOffset? TurnLimitAt(LaunchId launch)
    {
        var name = LaunchFiles.TurnFailedName(launch);
        try
        {
            return MarkAt(name) is { } at && File.ReadAllText(Path.Combine(options.LaunchesDirectory, name)).StartsWith(LaunchFiles.TurnLimitMark, StringComparison.Ordinal) ? at : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public bool IsOpen(LaunchId launch) => File.Exists(LaunchSecrets.PathFor(options.SecretsDirectory, launch));

    public void MarkQuotaRefused(LaunchId launch) =>
        OwnerOnly.WriteAtomically(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.QuotaRefusedSuffix), "unknown"u8.ToArray());

    public bool QuotaRefused(LaunchId launch) => MarkAt(launch.Value + LaunchFiles.QuotaRefusedSuffix) is not null;

    public bool RequestSwitch(LaunchId launch)
    {
        if (!IsOpen(launch))
        {
            return false;
        }

        OwnerOnly.EnsureDirectory(options.LaunchesDirectory);
        OwnerOnly.WriteAtomically(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SwitchSuffix), "switch"u8.ToArray());
        return true;
    }

    public bool SwitchRequested(LaunchId launch) => MarkAt(launch.Value + LaunchFiles.SwitchSuffix) is not null;

    public void NoteSession(LaunchId launch, string agent, string worktree)
    {
        var path = Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SessionNoteSuffix);
        if (File.Exists(path))
        {
            return;
        }

        OwnerOnly.EnsureDirectory(options.LaunchesDirectory);
        OwnerOnly.WriteAtomically(path, Encoding.UTF8.GetBytes(agent + "\n" + worktree));
    }

    public LaunchSessionNote? SessionNote(LaunchId launch)
    {
        var name = launch.Value + LaunchFiles.SessionNoteSuffix;
        try
        {
            return MarkAt(name) is { } at && File.ReadAllText(Path.Combine(options.LaunchesDirectory, name)).Split('\n', 2) is [var agent, var worktree]
                ? new LaunchSessionNote(agent, worktree, at)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public DateTimeOffset? PromptedAt(LaunchId launch) => MarkAt(LaunchFiles.PromptedName(launch));

    public void SindriTypes(LaunchId launch, string line)
    {
        _ = Directory.CreateDirectory(options.LaunchesDirectory);
        OwnerOnly.WriteAtomically(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SindriLineSuffix), Encoding.UTF8.GetBytes(line));
    }

    public bool Brief(LaunchId launch, string prompt, string? context) => ColumnBriefFile.Put(options.LaunchesDirectory, launch, prompt, context);

    // why: '.prompted' stands in for a session whose hooks mark no owner; once Sindri typed a line itself, it must not
    public DateTimeOffset? OwnerPromptedAt(LaunchId launch) =>
        MarkAt(LaunchFiles.OwnerPromptedName(launch)) ?? (MarkAt(launch.Value + LaunchFiles.SindriPromptedSuffix) is null ? PromptedAt(launch) : null);

    public bool ToolRunning(LaunchId launch) => MarkAt(LaunchFiles.ToolRunningName(launch)) is not null;

    public bool BackgroundRunning(LaunchId launch) => MarkAt(LaunchFiles.BackgroundWorkName(launch)) is not null;

    public bool TakenOver(LaunchId launch) => MarkAt(LaunchFiles.TakenOverName(launch)) is not null;

    public void MarkTakenOver(LaunchId launch, bool taken) => Mark(LaunchFiles.TakenOverName(launch), taken);

    public bool OwnerWaiting(LaunchId launch) => MarkAt(LaunchFiles.OwnerWaitingName(launch)) is not null;

    public void MarkOwnerWaiting(LaunchId launch, bool waiting) => Mark(LaunchFiles.OwnerWaitingName(launch), waiting);

    // Writes or deletes an engine marker file.
    private void Mark(string name, bool on)
    {
        var path = Path.Combine(options.LaunchesDirectory, name);
        try
        {
            if (on)
            {
                OwnerOnly.EnsureDirectory(options.LaunchesDirectory);
                OwnerOnly.WriteAtomically(path, []);
            }
            else
            {
                _ = OwnerOnly.TryDelete(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // boundary: a marker that can't be written leaves the session as it was; the engine marks it again at the next takeover or turn end
        }
    }

    public DateTimeOffset? NudgedAt(LaunchId launch) => MarkAt(LaunchFiles.NudgedName(launch));

    public void MarkNudged(LaunchId launch, DateTimeOffset at) => Touch(LaunchFiles.NudgedName(launch), at);

    public DateTimeOffset? RemindedAt(LaunchId launch) => MarkAt(LaunchFiles.RemindedName(launch));

    public void MarkReminded(LaunchId launch, DateTimeOffset at) => Touch(LaunchFiles.RemindedName(launch), at);

    private void Touch(string name, DateTimeOffset at)
    {
        var path = Path.Combine(options.LaunchesDirectory, name);
        try
        {
            OwnerOnly.EnsureDirectory(options.LaunchesDirectory);
            OwnerOnly.WriteAtomically(path, []);
            File.SetLastWriteTimeUtc(path, at.UtcDateTime);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // boundary: a marker that can't be written leaves the session as it was; the sweep tries again
        }
    }

    // When the hook-touched file was last written; null when it is gone or can't be read (a file that can't be read says nothing about the turn).
    private DateTimeOffset? MarkAt(string name)
    {
        var path = Path.Combine(options.LaunchesDirectory, name);
        try
        {
            return File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Forget(LaunchId launch)
    {
        LaunchSecrets.Delete(options.SecretsDirectory, launch);
        DeleteFlat(options, launch);
        DeleteIn(options.WrapsDirectory, Path.Combine(options.WrapsDirectory, launch.Value + ".log"));
        if (Directory.Exists(options.LaunchDirectory))
        {
            McpLaunchConfig.Delete(options.LaunchDirectory, launch);
        }
    }

    public IReadOnlyList<LaunchId> Launches()
    {
        var found = new HashSet<LaunchId>();
        if (Directory.Exists(options.LaunchesDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(options.LaunchesDirectory))
            {
                var match = PerLaunch.Match(Path.GetFileName(file));
                if (match.Success && LaunchId.TryParse(match.Groups["launch"].Value, provider: null, out var launch))
                {
                    _ = found.Add(launch);
                }
            }
        }

        AddNamed(found, options.SecretsDirectory, "*.hash");
        AddNamed(found, options.SecretsDirectory, "*.secret");
        AddNamed(found, options.PolicyDirectory, "LCH-*.settings.json");
        AddNamed(found, options.PolicyDirectory, "LCH-*.start.json");
        AddNamed(found, options.PolicyDirectory, "LCH-*.cursor-path");
        AddNamed(found, options.WrapsDirectory, "LCH-*.log");
        return [.. found];
    }

    private static void AddNamed(HashSet<LaunchId> found, string directory, string pattern)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(directory, pattern))
        {
            var name = Path.GetFileName(file);
            if (LaunchId.TryParse(name[..name.IndexOf('.', StringComparison.Ordinal)], provider: null, out var launch))
            {
                _ = found.Add(launch);
            }
        }
    }

    public int SweepStale(DateTimeOffset now, TimeSpan olderThan, Func<LaunchId, bool> live)
    {
        ArgumentNullException.ThrowIfNull(live);
        var removed = McpLaunchConfig.Sweep(options.LaunchDirectory, now, olderThan, live) + SweepSecrets(now, olderThan, live) + SweepSessionHomes(now, olderThan, live) + SweepSandboxFiles(now, olderThan, live);
        if (!Directory.Exists(options.LaunchesDirectory))
        {
            return removed;
        }

        foreach (var file in Directory.EnumerateFiles(options.LaunchesDirectory))
        {
            var match = PerLaunch.Match(Path.GetFileName(file));
            if (match.Success && LaunchId.TryParse(match.Groups["launch"].Value, provider: null, out var launch)
                && now - new DateTimeOffset(File.GetLastWriteTimeUtc(file)) > olderThan && !live(launch) && OwnerOnly.TryDelete(file))
            {
                removed++;
            }
        }

        return removed;
    }

    internal static void DeleteFlat(LauncherOptions options, LaunchId launch)
    {
        NoteTurnBeforeDelete(options, launch);
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.CaptureName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.SessionIdName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.TurnEndedName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.TurnFailedName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.StartedName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.ToolRunningName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.BackgroundWorkName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.BackgroundSinceName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.WaitingNotedName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.RemindedName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.NudgedName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SwitchSuffix));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.QuotaRefusedSuffix));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SessionNoteSuffix));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SindriLineSuffix));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.SindriPromptedSuffix));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, launch.Value + LaunchFiles.BriefSuffix));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.PromptedName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.OwnerPromptedName(launch)));   // why: after '.prompted', which stands in for it when it is absent
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.TakenOverName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.OwnerWaitingName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.LockWaitName(launch)));
        _ = OwnerOnly.TryDelete(Path.Combine(options.LaunchesDirectory, LaunchFiles.WrapLogName(launch)));
    }

    /// <summary>Deletes <paramref name="file"/> when its <paramref name="directory"/> exists; whatever is gone is fine.</summary>
    /// <param name="directory">The file's directory.</param>
    /// <param name="file">The file.</param>
    internal static void DeleteIn(string directory, string file)
    {
        if (Directory.Exists(directory))
        {
            _ = OwnerOnly.TryDelete(file);
        }
    }

    [GeneratedRegex("^(?<launch>LCH-[0-9a-f]{32})\\.(?:capture\\.json|session-id|turn-ended|turn-failed|started|tool-running|background-work|background-since|waiting-noted|nudged|reminded|prompted|owner-prompted|sindri-line|sindri-prompted|brief|switch|session-note|lock-wait|wrap\\.log)\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PerLaunch { get; }
}
