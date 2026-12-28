namespace Aw.Sindri.Core.Boards;

/// <summary>What became of one typed line.</summary>
public enum CardReplySend
{
    /// <summary>Nothing was typed.</summary>
    Refused = 1,

    /// <summary>The line and Enter arrived.</summary>
    Sent,

    /// <summary>Some of it may have arrived.</summary>
    Unknown,

    /// <summary>The line and Enter arrived, and no input box could be read to prove that the agent took it.</summary>
    Unchecked,

    /// <summary>Nothing was typed: the agent shows a list of options, and Enter would pick one.</summary>
    Asking,

    /// <summary>Nothing was typed: a draft that somebody left stands in the input box, and Enter would send it too.</summary>
    Draft,

    /// <summary>Nothing was typed: the prompt reads letters as commands (vim keys), and it did not go back to text.</summary>
    NoLetters,

    /// <summary>The line stands in the input box and Enter was not pressed: nothing tells the box from a question, which Enter would answer.</summary>
    NotEntered,
}
