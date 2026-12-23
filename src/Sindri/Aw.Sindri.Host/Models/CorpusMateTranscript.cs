using Aw.Redaction;
using Aw.Sindri.Core.Mate;
using Aw.Transcripts.Core.Ports;

namespace Aw.Sindri.Host.Models;

/// <summary>The Mate's conversation from the local transcripts. It only reads.</summary>
internal sealed class CorpusMateTranscript(ISessionMessages messages, IRedactor redactor) : IMateTranscript
{
    /// <inheritdoc />
    public ValueTask<MateTranscript?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken) => throw new NotSupportedException($"{messages} {redactor}");
}
