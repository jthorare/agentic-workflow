using Aw.Sindri.Features.RemoteAccess;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Opens the remote port whenever serve runs, unless a person turned remote access off (issue 5561, the owner's 2026-12-18 decision: on by default). Opening
/// the Sindri app starts serve, so it opens the port. The port opens AFTER the web server started and in the background: a port another program holds is
/// recorded and logged, and never stops or slows serve's own start. 'sindri remote status' and 'sindri doctor' say why the port is closed.
/// </summary>
/// <param name="access">Opens the port, in turn with a person's on and off.</param>
/// <param name="log">Says why the port stayed closed.</param>
/// <param name="services">Provides the web host's application lifetime.</param>
internal sealed partial class RemoteStart(RemoteSwitch access, ILogger<RemoteStart> log, IServiceProvider services) : IHostedLifecycleService, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Gets the one attempt to open the port: done once the port opened, stayed closed, or was left off.</summary>
    internal Task Opened { get; private set; } = Task.CompletedTask;

    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken)
    {
        // RemoteListener checks for a busy port and waits for the bind only after ApplicationStarted.
        var lifetime = services.GetRequiredService<IHostApplicationLifetime>();
        _ = lifetime.ApplicationStarted.Register(() => Opened = Task.Run(Open, CancellationToken.None));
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
            _stopping.Token.ThrowIfCancellationRequested();   // a stop that came before the application had started leaves the port closed
            var opened = await access.Start(_stopping.Token).ConfigureAwait(false);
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
