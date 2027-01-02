using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Host.Server;

/// <summary>Keeps serve's log within its limit (issue 7354): looks at the start and then every minute.</summary>
internal sealed partial class ServeLogHost(IServeLog file, TimeProvider clock, ILogger<ServeLogHost> log) : BackgroundService
{
    internal static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();   // a large log is no reason to hold up the start
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _ = file.Rotate();
            }
            catch (Exception e)   // boundary: a full disk or a changed folder must not stop serve; the next pass tries again
            {
                LogFailed(log, e.GetType().Name, e.Message);
            }

            try
            {
                await Task.Delay(Every, clock, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rotating serve.log threw {Type}: {Detail}; trying again")]
    private static partial void LogFailed(ILogger logger, string type, string detail);
}
