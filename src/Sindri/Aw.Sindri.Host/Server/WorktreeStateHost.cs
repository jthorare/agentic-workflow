using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Host.Server;

/// <summary>Reads the trees a cached worktree list asked about, four at a time (issue 6005).</summary>
internal sealed partial class WorktreeStateHost(IWorktreeStates states, ILogger<WorktreeStateHost> log) : BackgroundService
{
    private const int Parallel = 4;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ => Loop(stoppingToken)));

    private async Task Loop(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await states.ReadNext(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)   // boundary: one tree that can't be read must not stop the loop; it stays not read and the next list asks again
            {
                LogFailed(log, e.GetType().Name, e.Message);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A worktree read threw {Type}: {Detail}; going on with the next tree")]
    private static partial void LogFailed(ILogger logger, string type, string detail);
}
