using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>The agent session that is the Mate now, and where it is typed to.</summary>
/// <param name="Session">The session.</param>
/// <param name="Rex">Its Rex block, or null in tmux.</param>
internal sealed record MateSeat(ObservedSession Session, MateRexBlock? Rex)
{
    /// <summary>The conversation's name for a client.</summary>
    internal string Conversation => MateConversation.Of(Session.Ref.Provider.Value, Session.Ref.Id.Value);
}
