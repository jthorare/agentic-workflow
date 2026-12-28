namespace Aw.Sindri.Core.Mate;

/// <summary>What became of one message typed into the Mate's terminal.</summary>
public enum MateSend
{
    /// <summary>Nothing was typed: the terminal takes no input.</summary>
    Refused = 1,

    /// <summary>Nothing was typed: the Mate shows a list of options, and Enter would pick one.</summary>
    Asking,

    /// <summary>The message left the Mate's input box.</summary>
    Delivered,

    /// <summary>The message and Enter were typed, and the input box could not be read back.</summary>
    Sent,

    /// <summary>Some of it may have arrived.</summary>
    Uncertain,

    /// <summary>Nothing was typed: the Mate has not reported its start yet.</summary>
    Starting,

    /// <summary>Nothing was typed: a draft that somebody left stands in the input box, and Enter would send it too.</summary>
    Draft,

    /// <summary>Nothing was typed: the prompt reads letters as commands (vim keys), and it did not go back to text.</summary>
    NoLetters,

    /// <summary>Nothing was typed: the screen can't be read (the chat with any other session, issue 7040).</summary>
    Unreadable,

    /// <summary>The message stands in the input box and Enter was not pressed: nothing tells the box from a question, which Enter would answer.</summary>
    NotEntered,
}
