using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Reconciles persisted 'workflow.resume.requested' intents left pending after a crash or transient Temporal outage (issue 5252):
/// runs once the host acquires the lease and sweeps every 15 seconds while the lease is held, backing off exponentially on error.
/// </summary>
internal sealed partial class WorkflowResumeRecoveryHost(
    IServiceScopeFactory scopes,
    HeldLease held,
    TimeProvider clock,
    ILogger<WorkflowResumeRecoveryHost> log) : BackgroundService
{
    private static readonly TimeSpan _initialRetry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _maxRetry = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _sweep = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var backoff = _initialRetry;
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = await Step(backoff, stoppingToken).ConfigureAwait(false);
            if (delay is null)
            {
                return;
            }

            backoff = delay.Value.NextBackoff;
            try
            {
                await Task.Delay(delay.Value.Wait, clock, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private async Task<(TimeSpan Wait, TimeSpan NextBackoff)?> Step(TimeSpan backoff, CancellationToken stoppingToken)
    {
        try
        {
            if (held.Current is null)
            {
                return (_initialRetry, _initialRetry);
            }

            using var scope = scopes.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<IWorkflowResumeReconciler>().Reconcile(stoppingToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                var s = result.Value;
                if (s.Resumed + s.AlreadyDelivered + s.Stopped > 0)
                {
                    LogReconciled(log, s.Resumed, s.AlreadyDelivered, s.Stopped, s.Deferred);
                }

                return (_sweep, _initialRetry);
            }

            LogError(log, result.Error.Code, result.Error.Message);
            return (backoff, NextBackoff(backoff));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception e)   // boundary: a broken reconcile pass must never crash serve; retry with backoff
        {
            LogFailed(log, e.GetType().Name, e.Message);
            return (backoff, NextBackoff(backoff));
        }
    }

    private static TimeSpan NextBackoff(TimeSpan current)
    {
        var doubled = TimeSpan.FromTicks(current.Ticks * 2);
        return doubled > _maxRetry ? _maxRetry : doubled;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reconciled pending workflow resume intents: {Resumed} resumed, {AlreadyDelivered} already delivered, {Stopped} stopped, {Deferred} deferred")]
    private static partial void LogReconciled(ILogger logger, int resumed, int alreadyDelivered, int stopped, int deferred);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Workflow resume reconciliation returned {Code}: {Detail}; retrying with backoff")]
    private static partial void LogError(ILogger logger, string code, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Workflow resume reconciliation threw {Type}: {Detail}; retrying with backoff")]
    private static partial void LogFailed(ILogger logger, string type, string detail);
}
