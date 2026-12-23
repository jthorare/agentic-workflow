using Aw.Sindri.Core.Boards;
using Aw.Transcripts.Core.Ports;
using Aw.Transcripts.Core.Sessions;
using Aw.Transcripts.Core.Turns;

namespace Aw.Sindri.Host.Models;

/// <summary>The card's last agent message over the local transcript corpus. It only reads.</summary>
/// <param name="corpus">The transcript corpus.</param>
internal sealed class CorpusAgentLastMessage(ITranscriptCorpus corpus) : IAgentLastMessage
{
    private const int MaxCharacters = 20_000;

    /// <inheritdoc />
    public async ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken)
    {
        var listed = await corpus.ListSessions(new SessionQuery(DateTimeOffset.MinValue) { AgentSession = agentSession, IncludeSubagents = false }, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || listed.Value.Count == 0)
        {
            return null;
        }

        var read = await corpus.ReadSession(listed.Value[0].Ref, cancellationToken).ConfigureAwait(false);
        var text = read.IsError ? null : read.Value.Turns.LastOrDefault(static t => t.Role == TurnRole.Assistant)?.Text;

        // why: the question is at the end, so a longer message loses its start
        return text is { Length: > MaxCharacters } ? "..." + text[^MaxCharacters..] : text;
    }
}
