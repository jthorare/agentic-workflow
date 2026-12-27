using Aw.Redaction;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Transcripts.Core.Ports;

namespace Aw.Sindri.Host.Models;

/// <summary>The Mate's conversation from the local transcripts. It only reads.</summary>
/// <param name="messages">Follows one session's messages.</param>
/// <param name="redactor">The secret scrubber.</param>
internal sealed class CorpusMateTranscript(ISessionMessages messages, IRedactor redactor) : IMateTranscript
{
    /// <inheritdoc />
    public async ValueTask<MateTranscript?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken) =>
        await messages.Read(agentSession, after, most, cancellationToken).ConfigureAwait(false) is { } read
            ? new MateTranscript([.. read.Messages.Select(m => new MateLine(m.Seq, m.FromHuman, m.At, Clean(m.Text)))], read.Earlier, read.More)
            : null;

    /// <inheritdoc />
    public ValueTask<MateTranscript?> ReadBefore(string agentSession, long before, int most, CancellationToken cancellationToken) => throw new NotSupportedException();

    // why: the reader has scrubbed the text, but a control character inside a secret hides it there, and taking the character out makes the secret whole
    private string Clean(string text) => redactor.Scrub(PreviewRules.Plain(text)).Text;
}
