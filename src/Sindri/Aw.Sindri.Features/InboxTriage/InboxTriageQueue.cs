using System.Threading.Channels;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>
/// The in-memory queue of triage dispatches (Boards PR 7): a request that posts or reopens a question writes to it and returns, and the host's loop reads it and runs <see cref="IInboxTriageDispatcher"/>, whose
/// waits then block no request. The queue is lost on a restart; the question stays in the owner's queue and a reopen queues it again.
/// </summary>
internal sealed class InboxTriageQueue : IInboxTriageScheduler
{
    private readonly Channel<(WorkflowQuestionPayload Question, int Attempt)> _channel = Channel.CreateUnbounded<(WorkflowQuestionPayload, int)>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>Gets the reader the host loop takes dispatches from.</summary>
    internal ChannelReader<(WorkflowQuestionPayload Question, int Attempt)> Reader => _channel.Reader;

    public void Schedule(WorkflowQuestionPayload question, int attempt)
    {
        ArgumentNullException.ThrowIfNull(question);
        _ = _channel.Writer.TryWrite((question, attempt));
    }
}
