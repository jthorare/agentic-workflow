using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-CHAT-001: nothing can be typed into the session: it runs outside Sindri's own tmux server, has no chat, or its terminal takes no input (issue 7040).</summary>
    public static readonly ErrorDefinition SessionCannotSend = new("SND-CHAT-001", ErrorKind.Unavailable, "This session can't be typed into from Sindri");

    /// <summary>SND-CHAT-002: the message was written for another conversation than the session has now, so nothing was typed (issue 7040).</summary>
    public static readonly ErrorDefinition SessionConversationChanged = new("SND-CHAT-002", ErrorKind.Conflict, "The session has a new conversation");

    /// <summary>SND-CHAT-003: the agent shows a list to pick from, so nothing was typed (issue 7040; fix: answer in its terminal).</summary>
    public static readonly ErrorDefinition SessionAsking = new("SND-CHAT-003", ErrorKind.Conflict, "The agent is asking a question");

    /// <summary>SND-CHAT-004: the message id was used for another message, or is too old to tell whether it was typed, so nothing was typed (issue 7040; fix: send with a new id).</summary>
    public static readonly ErrorDefinition SessionMessageRefused = new("SND-CHAT-004", ErrorKind.Conflict, "This message id can't be used");

    /// <summary>SND-CHAT-005: the receipts of the messages to sessions can't be read or saved, so nothing was typed; they are never reset (issue 7040).</summary>
    public static readonly ErrorDefinition SessionReceiptsInvalid = new("SND-CHAT-005", ErrorKind.Unavailable, "The sessions' message receipts can't be used");

    /// <summary>SND-CHAT-006: the place to read older messages before is not one in the session's transcript, or the transcript can't be read (issue 7040; fix: ask without 'before').</summary>
    public static readonly ErrorDefinition SessionPlaceRefused = new("SND-CHAT-006", ErrorKind.Conflict, "This place in the conversation can't be used");

    /// <summary>SND-CHAT-007: the session's screen can't be read, so Sindri can't tell what an Enter would do and typed nothing (issue 7040; fix: try again).</summary>
    public static readonly ErrorDefinition SessionScreenUnreadable = new("SND-CHAT-007", ErrorKind.Unavailable, "Sindri can't read the agent's screen right now");

    /// <summary>SND-CHAT-008: somebody's draft stands in the agent's input box, and Enter would send it too, so nothing was typed (issue 7040).</summary>
    public static readonly ErrorDefinition SessionDraft = new("SND-CHAT-008", ErrorKind.Conflict, "A draft stands in the agent's input box");

    /// <summary>SND-CHAT-009: the agent's prompt reads letters as commands (vim keys) and did not go back to text, so nothing was typed (issue 7040).</summary>
    public static readonly ErrorDefinition SessionNoLetters = new("SND-CHAT-009", ErrorKind.Conflict, "The agent's prompt doesn't take letters");

    private static ErrorDefinition[] EveryChat() => [SessionCannotSend, SessionConversationChanged, SessionAsking, SessionMessageRefused, SessionReceiptsInvalid, SessionPlaceRefused, SessionScreenUnreadable, SessionDraft, SessionNoLetters];
}
