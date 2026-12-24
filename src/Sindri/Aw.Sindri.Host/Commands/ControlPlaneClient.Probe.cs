using Aw.Kernel;
using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Host.Commands;

internal sealed partial class ControlPlaneClient
{
    private Result<(ControlEndpoint Endpoint, Ping Ping)>? _found;

    /// <summary>Records a control plane the caller just proved is up, so this client's next call doesn't ping it again (#3727).</summary>
    /// <param name="found">The probe's successful answer.</param>
    internal void Remember((ControlEndpoint Endpoint, Ping Ping) found) => _found = found;

    /// <summary>Pings the control plane this home records, reading the record now and not the one an earlier call found: it may have restarted.</summary>
    /// <param name="ct">Cancels the ping.</param>
    /// <returns>True when it answers with the recorded pid and epoch.</returns>
    internal async Task<bool> Answers(CancellationToken ct)
    {
        var found = await probe.Check(ct).ConfigureAwait(false);
        if (found.IsSuccess)
        {
            _found = found;   // only on success: a stale record must not take away the control plane this client has
        }

        return found.IsSuccess;
    }

    /// <summary>The control plane: the answer of an earlier successful ping of this process, else a ping now. A failed call forgets it.</summary>
    private async ValueTask<Result<(ControlEndpoint Endpoint, Ping Ping)>> Find(CancellationToken ct)
    {
        if (_found is { } known)
        {
            return known;
        }

        var found = await probe.Check(ct).ConfigureAwait(false);
        if (found.IsSuccess)
        {
            _found = found;
        }

        return found;
    }
}
