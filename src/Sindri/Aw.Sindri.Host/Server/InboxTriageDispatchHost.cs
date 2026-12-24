using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.InboxTriage;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Runs the queued triage dispatches (Boards PR 7): reads <see cref="InboxTriageQueue"/> and gives each question to <see cref="IInboxTriageDispatcher"/> on its own task, so the dispatcher's waits (the
/// view catching up, 1 s then 4 s between tries) never hold a request or another question. A failed dispatch is logged and the question stays with the owner.
/// The queue lives in memory, so a restart, a missing 'inbox-triage' workflow or three failed tries would leave an Open question that nothing starts. The loop therefore re-queues every Open question at start and
/// every five minutes: the dispatcher's run number makes a question that already has a run a dedupe, so a sweep starts nothing twice.
/// </summary>
internal sealed partial class InboxTriageDispatchHost(InboxTriageQueue queue, IInboxTriageDispatcher dispatcher, IViewReader views, TimeProvider clock, ILogger<InboxTriageDispatchHost> log) : BackgroundService
{
    /// <summary>How often the Open questions are queued again.</summary>
    internal static readonly TimeSpan SweepEvery = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _ = Sweeps(stoppingToken);
        try
        {
            await foreach (var (question, attempt) in queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                _ = Dispatch(question, attempt, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown: what is queued stays with the owner
        }
    }

    private async Task Sweeps(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(SweepEvery, clock);
            do
            {
                await Sweep(stoppingToken).ConfigureAwait(false);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown
        }
    }

    private async Task Sweep(CancellationToken stoppingToken)
    {
        try
        {
            var rows = await views.List<InboxTriageRow>(ViewNames.InboxTriage, stoppingToken).ConfigureAwait(false);
            if (rows.IsError)
            {
                LogSweepFailed(log, rows.Error.Code, rows.Error.Message);
                return;
            }

            foreach (var row in rows.Value.Where(static r => r.State == TriageState.Open))
            {
                queue.Schedule(new WorkflowQuestionPayload(row.Run, row.Node, row.Question, row.Choices, Default: null, TimeoutAt: null, By: "service:triage") { Item = row.Item }, row.Attempt);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown
        }
        catch (Exception e)   // boundary: a broken sweep must never crash serve; the next one tries again
        {
            LogSweepFailed(log, e.GetType().Name, e.Message);
        }
    }

    private async Task Dispatch(WorkflowQuestionPayload question, int attempt, CancellationToken stoppingToken)
    {
        try
        {
            var done = await dispatcher.Dispatch(question, attempt, stoppingToken).ConfigureAwait(false);
            if (done.IsError)
            {
                LogGaveUp(log, question.Run.Value, question.Node.Value, done.Error.Code, done.Error.Message);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown
        }
        catch (Exception e)   // boundary: one question's triage must never stop the loop or serve
        {
            LogThrew(log, question.Run.Value, question.Node.Value, e.GetType().Name, e.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Triage of {Run}/{Node} gave up with {Code}: {Detail}; the question stays with the owner")]
    private static partial void LogGaveUp(ILogger logger, string run, string node, string code, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sweep of open triage questions failed with {Code}: {Detail}; it runs again in five minutes")]
    private static partial void LogSweepFailed(ILogger logger, string code, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Triage of {Run}/{Node} threw {Type}: {Detail}; the question stays with the owner")]
    private static partial void LogThrew(ILogger logger, string run, string node, string type, string detail);
}
