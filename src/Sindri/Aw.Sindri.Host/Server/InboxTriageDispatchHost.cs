using Aw.Sindri.Core.Triage;
using Aw.Sindri.Features.InboxTriage;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Runs the queued triage dispatches (Boards PR 7): reads <see cref="InboxTriageQueue"/> and gives each question to <see cref="IInboxTriageDispatcher"/> on its own task, so the dispatcher's waits (the
/// view catching up, 1 s then 4 s between tries) never hold a request or another question. A failed dispatch is logged and the question stays with the owner.
/// </summary>
internal sealed partial class InboxTriageDispatchHost(InboxTriageQueue queue, IInboxTriageDispatcher dispatcher, ILogger<InboxTriageDispatchHost> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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

    private async Task Dispatch(Core.Events.WorkflowQuestionPayload question, int attempt, CancellationToken stoppingToken)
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Triage of {Run}/{Node} threw {Type}: {Detail}; the question stays with the owner")]
    private static partial void LogThrew(ILogger logger, string run, string node, string type, string detail);
}
