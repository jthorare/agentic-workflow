using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Core.Ports;

namespace Aw.Transcripts.Infrastructure;

/// <summary><see cref="ISessionMessages"/> over the transcript files.</summary>
internal sealed class FileSessionMessages : ISessionMessages
{
    public ValueTask<SessionMessages?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken) => throw new NotSupportedException();
}
