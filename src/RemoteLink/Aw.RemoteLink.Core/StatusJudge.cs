namespace Aw.RemoteLink.Core;

/// <summary>Reads what the computer's status allows: whether Sindri may be used, and which install it is.</summary>
internal static class StatusJudge
{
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

        // Enabled is false only after a person ran 'sindri remote off'. Enabled and not listening has a reason of its own.
        return status.Enabled == true
            ? DialOutcome.Stop(LinkFailure.Other, ClosedText(status.ClosedReason))
            : DialOutcome.Stop(LinkFailure.RemoteOff, "remote access is off on the computer");
    }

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
        if (status.Install is not { } install || status.RemotePort is not { } port)
        {
            return DialOutcome.Stop(LinkFailure.Other, "the computer named no install id or no remote port (update Sindri on the computer)");
        }

        if (run.Stored.Paired is { } paired && paired.Install != install)
        {
            return DialOutcome.Stop(LinkFailure.ComputerChanged, Changed(paired.Install, install));
        }

        run.Install = install;
        run.RemotePort = port;
        return null;
    }

    internal static string Changed(InstallId? was, InstallId? now) =>
        LinkRules.Clean($"another Sindri answers behind this computer than the one this phone paired with (was install {was?.Value ?? "unknown"}, now install {now?.Value ?? "unknown"})");
}
