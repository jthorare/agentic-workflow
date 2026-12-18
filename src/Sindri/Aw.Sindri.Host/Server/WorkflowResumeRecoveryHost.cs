using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Reconciles persisted 'workflow.resume.requested' intents left pending after a crash or transient Temporal outage (issue 5252):
/// runs once the host acquires the lease and sweeps every 15 seconds while the lease is held.
/// </summary>
internal sealed partial class WorkflowResumeRecoveryHost(
    IServiceScopeFactory scopes,
    HeldLease held,
    TimeProvider clock,
    ILogger<WorkflowResumeRecoveryHost> log) : BackgroundService
{
    private static readonly TimeSpan _retry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _sweep = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (held.Current is not null)
                {
                    using var scope = scopes.CreateScope();
                    var reconciler = scope.ServiceProvider.GetRequiredService<IWorkflowResumeReconciler>();
                    var result = await reconciler.Reconcile(stoppingToken).ConfigureAwait(false);
                    if (result.IsSuccess)
                    {
                        var s = result.Value;
                        if (s.Resumed + s.AlreadyDelivered + s.Stopped > 0)
                        {
                            LogReconciled(log, s.Resumed, s.AlreadyDelivered, s.Stopped, s.Deferred);
                        }

                        await Task.Delay(_sweep, clock, stoppingToken).ConfigureAwait(false);
                        continue;
                    }
                }

                await Task.Delay(_retry, clock, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)   // boundary: a broken reconcile pass must never crash serve; retry next tick
            {
                LogFailed(log, e.GetType().Name, e.Message);
                await Task.Delay(_retry, clock, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reconciled pending workflow resume intents: {Resumed} resumed, {AlreadyDelivered} already delivered, {Stopped} stopped, {Deferred} deferred")]
    private static partial void LogReconciled(ILogger logger, int resumed, int alreadyDelivered, int stopped, int deferred);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Workflow resume reconciliation threw {Type}: {Detail}; retrying")]
    private static partial void LogFailed(ILogger logger, string type, string detail);
}
