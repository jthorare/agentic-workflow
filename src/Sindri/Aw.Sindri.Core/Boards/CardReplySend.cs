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
}
