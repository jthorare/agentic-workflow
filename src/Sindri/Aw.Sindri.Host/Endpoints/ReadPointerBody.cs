using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.MoveReadPointer;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/messages/conversations/{id}/read and /unread (messages spec §8.2): '{ts}'.</summary>
/// <param name="Ts">The Slack ts the pointer moves to (read) or from (unread).</param>
internal sealed record ReadPointerBody(string? Ts = null)
{
    /// <summary>The request.</summary>
    /// <param name="conversation">The conversation from the route.</param>
    /// <param name="move">Read or unread.</param>
    /// <returns>The request, or SND-CLI-003 for a missing or malformed ts.</returns>
    internal Result<MoveReadPointerRequest> ToRequest(string conversation, ReadPointerMove move) =>
        MessageTs.TryParse(Ts, out var ts)
            ? new MoveReadPointerRequest(conversation, ts, move)
            : SindriErrors.InvalidInput.With($"'ts' must be a Slack ts (seconds, a dot and six digits), not '{Ts}'");
}
