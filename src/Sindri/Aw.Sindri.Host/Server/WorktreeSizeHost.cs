using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Host.Server;

/// <summary>Measures the worktree folders the list asked about, one at a time (issue 5042): GET /sindri/worktrees only reads the sizes this loop found.</summary>
internal sealed partial class WorktreeSizeHost(IWorktreeSizes sizes, ILogger<WorktreeSizeHost> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await sizes.MeasureNext(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)   // boundary: one folder that can't be measured must not stop the loop; its size stays null and the next list asks again
            {
                LogFailed(log, e.GetType().Name, e.Message);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A worktree size measure threw {Type}: {Detail}; going on with the next folder")]
    private static partial void LogFailed(ILogger logger, string type, string detail);
}
