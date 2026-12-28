using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.SessionChat;

/// <summary>A session a chat was asked for.</summary>
/// <param name="Session">The session, as last seen.</param>
/// <param name="Ended">True when it left the list of live sessions.</param>
internal sealed record SessionSeat(ObservedSession Session, bool Ended)
{
    /// <summary>The conversation's name for a client: this session in this very process.</summary>
    internal string Conversation => MateConversation.Of(Session.Ref.Provider.Value, Session.Ref.Id.Value, Session.Pid, Session.StartTicks);
}
