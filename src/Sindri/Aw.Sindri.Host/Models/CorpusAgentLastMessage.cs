using Aw.Sindri.Core.Boards;
using Aw.Transcripts.Core.Ports;

namespace Aw.Sindri.Host.Models;

/// <summary>The card's last agent message from the local transcripts. It only reads.</summary>
/// <param name="replies">The newest agent turn of a session.</param>
internal sealed class CorpusAgentLastMessage(ILastAgentReply replies) : IAgentLastMessage
{
    private const int MaxCharacters = 20_000;

    /// <inheritdoc />
    public async ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken)
    {
        var text = await replies.Of(agentSession, cancellationToken).ConfigureAwait(false);

        // why: the question is at the end, so a longer message loses its start
        return text is { Length: > MaxCharacters } ? "..." + text[^MaxCharacters..] : text;
    }
}
