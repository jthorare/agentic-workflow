using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Opens the remote port whenever serve runs, unless a person turned remote access off (issue 5561, the owner's 2026-12-18 decision: on by default). Opening
/// the Sindri app starts serve, so it opens the port. The port opens AFTER the web server started and in the background: a port another program holds is
/// recorded and logged, and never stops or slows serve's own start. 'sindri remote status' and 'sindri doctor' say why the port is closed.
/// </summary>
/// <param name="store">Where the state is kept.</param>
/// <param name="listener">The remote port.</param>
/// <param name="log">Says why the port stayed closed.</param>
internal sealed partial class RemoteStart(IPairedDeviceStore store, IRemoteListener listener, ILogger<RemoteStart> log) : IHostedLifecycleService, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Gets the one attempt to open the port: done once the port opened, stayed closed, or was left off.</summary>
    internal Task Opened { get; private set; } = Task.CompletedTask;

    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken)
    {
        Opened = Task.Run(Open, CancellationToken.None);   // every hosted service has started here, the web server too
        return Task.CompletedTask;
    }

    public Task StoppingAsync(CancellationToken cancellationToken) => _stopping.CancelAsync();

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void Dispose() => _stopping.Dispose();

    private async Task Open()
    {
        try
        {
            var state = await store.State(_stopping.Token).ConfigureAwait(false);
            if (state.IsError || !state.Value.Enabled)
            {
                return;
            }

            var opened = await listener.Open(_stopping.Token).ConfigureAwait(false);
            if (opened.IsError)
            {
                LogClosed(log, opened.Error.Code, opened.Error.Message);
            }
        }
        catch (OperationCanceledException)
        {
            // serve is stopping
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} remote access is on but its port is closed: {Reason}")]
    private static partial void LogClosed(ILogger logger, string code, string reason);
}
