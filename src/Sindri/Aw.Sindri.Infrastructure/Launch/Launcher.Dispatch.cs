using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class Launcher
{
    /// <inheritdoc/>
    public async ValueTask<LaunchResult> Launch(LaunchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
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
}
