using Aw.Redaction;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Transcripts.Core;
using Aw.Transcripts.Core.Messages;
using Aw.Transcripts.Core.Ports;

namespace Aw.Sindri.Host.Models;

/// <summary>The Mate's conversation from the local transcripts. It only reads.</summary>
/// <param name="messages">Follows one session's messages.</param>
/// <param name="redactor">The secret scrubber.</param>
internal sealed class CorpusMateTranscript(ISessionMessages messages, IRedactor redactor) : IMateTranscript
{
    /// <inheritdoc />
    public async ValueTask<MateTranscript?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken) =>
        Lines(await messages.Read(agentSession, after, most, cancellationToken).ConfigureAwait(false));

    /// <inheritdoc />
    public async ValueTask<MateTranscript?> ReadBefore(string agentSession, long before, int most, CancellationToken cancellationToken) =>
        Lines(await messages.ReadBefore(agentSession, before, most, cancellationToken).ConfigureAwait(false));

    private MateTranscript? Lines(SessionMessages? read) => read is null
        ? null
        : new MateTranscript([.. read.Messages.Select(m => new MateLine(m.Seq, m.FromHuman, m.At, Clean(m.Text)))], read.Earlier, read.More) { Before = read.Before, Provider = Agent(read.Provider) };

    private static string? Agent(TranscriptProvider? provider) => provider switch
    {
        TranscriptProvider.ClaudeCode => "claude-code",
        TranscriptProvider.Codex => "codex",
        TranscriptProvider.Antigravity => "antigravity",
        TranscriptProvider.Cursor or null => null,
        _ => null,
    };

    // why: the reader has scrubbed the text, but a control character inside a secret hides it there, and taking the character out makes the secret whole
    private string Clean(string text) => redactor.Scrub(PreviewRules.Plain(text)).Text;
}
