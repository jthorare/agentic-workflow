namespace Aw.RemoteLink.Core;

/// <summary>Reads what the computer's status allows: whether Sindri may be used, and which install it is.</summary>
internal static class StatusJudge
{
    private const int MaxPort = 65535;

    internal static DialOutcome? Unusable(SindriStatus status)
    {
        if (!status.Running)
        {
            return DialOutcome.Stop(LinkFailure.SindriNotRunning, "Sindri isn't running on the computer");
        }

        if (status.Enabled == true && status.Listening)
        {
            return null;
        }

        // A port that gives a reason stays closed, whatever else is said.
        if (status.Enabled == true && string.Equals(status.ClosedCode, LinkRules.PortOpeningCode, StringComparison.Ordinal) && string.IsNullOrWhiteSpace(status.ClosedReason))
        {
            return StillStarting();
        }

        // Enabled is false only after a person ran 'sindri remote off'. Enabled and not listening has a reason of its own.
        return status.Enabled == true
            ? DialOutcome.Stop(LinkFailure.PortClosed, ClosedText(status.ClosedReason))
            : DialOutcome.Stop(LinkFailure.RemoteOff, "remote access is off on the computer");
    }

    /// <summary>Reads why the computer made no pair code, or null when the refusal is none the link knows.</summary>
    internal static DialOutcome? PairRefusal(string stderr)
    {
        if (stderr.Contains(LinkRules.PortOpeningCode, StringComparison.Ordinal))
        {
            return StillStarting();
        }

        // why: one code for "off" and for "closed", and 'status' found it on and open a moment ago
        return stderr.Contains("SND-REMOTE-004", StringComparison.Ordinal)
            ? DialOutcome.Stop(LinkFailure.PortClosed, "the computer made no pair code: its remote port is closed or remote access is off (run 'sindri remote status' there)")
            : null;
    }

    private static DialOutcome StillStarting() => DialOutcome.Stop(LinkFailure.SindriStarting, "Sindri is still starting on the computer");

    /// <summary>Tells whether a running Sindri is past opening its remote port: it listens, remote access is off, or it says why the port is closed.</summary>
    internal static bool Settled(SindriStatus status) => status.Listening || status.Enabled == false || !string.IsNullOrWhiteSpace(status.ClosedReason);

    private static string ClosedText(string? reason) =>
        string.IsNullOrWhiteSpace(reason)
            ? "remote access is on, but its port isn't listening (run 'sindri doctor' on the computer)"
            : "remote access is on, but its port isn't listening: " + LinkRules.Clean(reason);

    // No install id, no traffic: nothing could tell this Sindri from another program on the port, so no forward and no secret.
    // A paired phone also stops here when another install answers: the credential belongs to one install.
    internal static DialOutcome? Remember(DialRun run, SindriStatus status)
    {
        if (status.Install is not { } install || status.RemotePort is not (>= 1 and <= MaxPort and var port))
        {
            return DialOutcome.Stop(LinkFailure.Other, "the computer named no install id or no usable remote port (update Sindri on the computer)");
        }

        if (run.Stored.Paired is { } paired && paired.Install != install)
        {
            return DialOutcome.Stop(new InstallChange(paired.Install, install));
        }

        run.Install = install;
        run.RemotePort = port;
        return null;
    }
}
