using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Opens the remote port when serve starts with remote access recorded as on (boards PR 13): 'sindri remote on' holds across restarts. A port that can't open
/// is logged and serve starts all the same; 'sindri doctor' and 'sindri remote status' then show it is not listening.
/// </summary>
/// <param name="store">Where the state is kept.</param>
/// <param name="listener">The remote port.</param>
/// <param name="log">Says why the port stayed closed.</param>
internal sealed partial class RemoteStart(IPairedDeviceStore store, IRemoteListener listener, ILogger<RemoteStart> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var state = await store.State(cancellationToken).ConfigureAwait(false);
        if (state.IsError || !state.Value.Enabled)
        {
            return;
        }

        var opened = await listener.Open(cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            LogClosed(log, opened.Error.Code, opened.Error.Message);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} remote access is on but its port is closed: {Reason}")]
    private static partial void LogClosed(ILogger logger, string code, string reason);
}
