using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class Launcher
{
    /// <inheritdoc/>
    public async ValueTask<LaunchResult> Launch(LaunchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = _starting.AddOrUpdate(request.Launch, 1, static (_, n) => n + 1);
        try
        {
            return await LaunchInTurn(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (_starting.AddOrUpdate(request.Launch, 0, static (_, n) => n - 1) <= 0)
            {
                _ = _starting.TryRemove(new KeyValuePair<LaunchId, int>(request.Launch, 0));
            }
        }
    }

    private async ValueTask<LaunchResult> LaunchInTurn(LaunchRequest request, CancellationToken cancellationToken)
    {
        using var turn = await _gates.Turn(request.Launch, cancellationToken).ConfigureAwait(false);
        if (stages is not null && await stages.Check(request, dispatch: false, cancellationToken).ConfigureAwait(false) is { IsError: true } stale)
        {
            return Fail(stale.Error);
        }

        if (_started.TryGetValue(request.Launch, out var existing))
        {
            return existing;
        }

        var result = await Start(request, cancellationToken).ConfigureAwait(false);
        if (result is StartedLaunch started)
        {
            _started[request.Launch] = started;
        }

        return result;
    }

    private async ValueTask<LaunchResult> Dispatch(LaunchRequest request, AgentEntry entry, ISessionHost host, Prepared prepared, CancellationToken cancellationToken)
    {
        if (stages is not null && await stages.Check(request, dispatch: true, cancellationToken).ConfigureAwait(false) is { IsError: true } refusedStage)
        {
            await Cleanup(request.Launch).ConfigureAwait(false);
            return Fail(refusedStage.Error);
        }

        return await Run(request, entry, host, prepared, cancellationToken).ConfigureAwait(false);
    }
}
