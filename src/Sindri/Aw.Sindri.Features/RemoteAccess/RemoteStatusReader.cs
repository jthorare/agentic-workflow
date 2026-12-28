using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>Builds the status from the stored state, the listener and the devices: the one place the remote slices share.</summary>
/// <param name="store">The state and the devices.</param>
/// <param name="listener">The remote port.</param>
/// <param name="builds">Names the build that answers.</param>
/// <param name="connections">Knows an off that could not be recorded.</param>
/// <param name="wrongCodes">Counts the wrong pair codes past the limit.</param>
/// <param name="sleep">What the computer's sleep does while the port is open.</param>
internal sealed class RemoteStatusReader(IPairedDeviceStore store, IRemoteListener listener, IBuildStamps builds, RemoteConnections connections, RemoteWrongCodes wrongCodes, ISleepPlanner sleep)
{
    /// <summary>Why the port is closed after an off that could not be recorded.</summary>
    internal const string UnrecordedOff = "'sindri remote off' closed it, but that isn't recorded, so the next start opens it again (fix: run 'sindri remote off' again)";

    internal async ValueTask<Result<RemoteStatusResponse>> Read(CancellationToken cancellationToken)
    {
        var state = await store.State(cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        var install = await store.InstallKey(cancellationToken).ConfigureAwait(false);
        if (install.IsError)
        {
            return install.Error;
        }

        var devices = await store.Devices(cancellationToken).ConfigureAwait(false);
        if (devices.IsError)
        {
            return devices.Error;
        }

        var (listening, reason, code) = Now(state.Value.Enabled);
        var plan = await Sleeping(state.Value.Enabled, cancellationToken).ConfigureAwait(false);
        return new RemoteStatusResponse(state.Value.Enabled, Running: true, listening,
            reason, listener.Port, install.Value, builds.Running() ?? "dev",
            RemoteTunnel.Command(listener.Port, listener.SshTarget), RemoteTunnel.Url(listener.Port), [.. devices.Value.Select(RemoteDeviceView.From)])
        {
            ClosedCode = code,
            WrongCodesRefused = wrongCodes.Refused is > 0 and var refused ? refused : null,
            Sleep = plan,
        };
    }

    // why this order: an open that ends in between leaves its reason behind, so a failed one is never called opening
    private (bool Listening, string? Reason, string? Code) Now(bool enabled)
    {
        var opening = listener.Opening;
        var listening = listener.Listening;
        if (!enabled || listening)
        {
            return (listening, null, null);
        }

        var why = connections.Off ? UnrecordedOff : listener.ClosedReason;
        return (listening, why, opening && why is null ? SindriErrors.RemoteOpening.Code : null);
    }

    // why null: with the port closed or remote access off there is nothing to keep awake for
    private async ValueTask<string?> Sleeping(bool enabled, CancellationToken cancellationToken) =>
        enabled && listener.Listening ? Word(await sleep.Plan(cancellationToken).ConfigureAwait(false), sleep.Holding) : null;

    private static string Word(SleepPlan plan, bool holding) => plan switch
    {
        SleepPlan.KeptAwake => holding ? RemoteStatusResponse.KeptAwake : RemoteStatusResponse.NotHeld,
        SleepPlan.SwitchedOff => RemoteStatusResponse.SwitchedOff,
        SleepPlan.OnBattery => RemoteStatusResponse.OnBattery,
        SleepPlan.NoTool => RemoteStatusResponse.NoTool,
        _ => throw new ArgumentOutOfRangeException(nameof(plan), plan, message: null),
    };
}
