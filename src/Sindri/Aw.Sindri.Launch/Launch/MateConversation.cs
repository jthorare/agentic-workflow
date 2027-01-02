using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Which conversation a Mate start runs on (issue 5966), from the agent's catalog entry, the way a card's agent resumes:
/// the entry's resume template with the stored session id, checked against the entry's id pattern.
/// </summary>
/// <param name="Id">The conversation's id: the resumed one, a new one Sindri chose for an agent that takes it, or null while the agent has not reported its own.</param>
/// <param name="Arguments">What the agent's command line gets for it, after the Mate's own arguments.</param>
/// <param name="Resumed">True when the agent is told to resume <paramref name="Id"/>.</param>
/// <param name="Note">Why a start that was asked to resume began a new conversation, else null.</param>
internal sealed record MateConversation(SessionId? Id, IReadOnlyList<string> Arguments, bool Resumed, string? Note)
{
    private const string IdSlot = "{sessionId}";

    /// <summary>The conversation for a start of <paramref name="agent"/>.</summary>
    /// <param name="agent">The agent's catalog entry.</param>
    /// <param name="last">The record to resume, or null for a new conversation on purpose.</param>
    /// <returns>The resumed conversation, or a new one with the reason when <paramref name="last"/> can't be resumed.</returns>
    internal static MateConversation For(AgentEntry agent, MateRecord? last)
    {
        if (last is null)
        {
            return Fresh(agent, note: null);
        }

        var known = last.ConversationWith(agent.Id);   // the one it had when it was the Mate before another agent, too (issue 5696)
        if (known is null && last.Agent is { } was && was != agent.Id)
        {
            return Fresh(agent, $"This is a new conversation: the last one ran on {was.Value}, and the Mate now starts on {agent.Id.Value}.");
        }

        if (known is not { } id)
        {
            return Fresh(agent, "This is a new conversation: Sindri did not know the id of the last one, so it could not be resumed.");
        }

        return ResumeArguments(agent, id) is { } arguments
            ? new MateConversation(id, arguments, Resumed: true, Note: null)
            : Fresh(agent, $"This is a new conversation: {agent.Label} has no resume command that takes the last one's id.");
    }

    // An agent that takes a pre-chosen id gets one, so the conversation can be resumed without waiting for the agent to report it.
    private static MateConversation Fresh(AgentEntry agent, string? note)
    {
        var slot = agent.SessionIdMode == SessionIdMode.PreChosenUuid ? agent.Open.ToList().IndexOf(IdSlot) : -1;
        if (slot < 2)
        {
            return new MateConversation(Id: null, [], Resumed: false, note);   // no '{bin}', flag, '{sessionId}' in the open template
        }

        var id = SessionId.From(Guid.NewGuid().ToString("D"));
        return new MateConversation(id, [agent.Open[slot - 1], id.Value], Resumed: false, note);
    }

    // The entry's resume template without its '{bin}'; null when it wants a value the Mate has none for, or the id fails the entry's pattern.
    private static string[]? ResumeArguments(AgentEntry agent, SessionId id)
    {
        if (agent.Resume is not { Count: > 1 } template || !string.Equals(template[0], "{bin}", StringComparison.Ordinal) || !SessionIdRules.IsUsable(agent, id))
        {
            return null;
        }

        string[] arguments = [.. template.Skip(1).Select(a => a.Replace(IdSlot, id.Value, StringComparison.Ordinal))];
        return arguments.Any(static a => a.Contains('{', StringComparison.Ordinal)) ? null : arguments;
    }
}
