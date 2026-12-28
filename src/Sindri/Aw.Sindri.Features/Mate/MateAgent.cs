using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>The agent session that is the Mate now, and where it is typed to.</summary>
/// <param name="Session">The session.</param>
/// <param name="Rex">Its Rex block, or null in tmux.</param>
internal sealed record MateAgent(ObservedSession Session, MateRexBlock? Rex)
{
    /// <summary>The process and its terminal.</summary>
    internal MateTarget Target => new(Rex, Session.Pid, Session.StartTicks);

    /// <summary>The conversation's name for a client: this session in this very process.</summary>
    internal string Conversation => MateConversation.Of(Session.Ref.Provider.Value, Session.Ref.Id.Value, Session.Pid, Session.StartTicks);
}
