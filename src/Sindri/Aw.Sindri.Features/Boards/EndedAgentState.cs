namespace Aw.Sindri.Features.Boards;

/// <summary>Where one of the agents that ended together stands (issue 7063).</summary>
internal enum EndedAgentState
{
    /// <summary>The button brings it back.</summary>
    Can,

    /// <summary>It was asked to come back and has not got its message yet.</summary>
    Coming,

    /// <summary>It got its message.</summary>
    Back,

    /// <summary>It was asked, and it did not start or the message may not have arrived.</summary>
    Failed,

    /// <summary>A person took its message back.</summary>
    TakenBack,

    /// <summary>No card on a board has it.</summary>
    NoCard,

    /// <summary>Its card is finished or merged.</summary>
    Done,

    /// <summary>Its card is hands-off.</summary>
    HandsOff,

    /// <summary>An agent runs on its card again.</summary>
    Works,

    /// <summary>A message that waits on its card brings it back.</summary>
    Message,

    /// <summary>It comes back only with Resume on its card.</summary>
    OwnButton,

    /// <summary>A person must first release a message on its card.</summary>
    Held,

    /// <summary>Its conversation can't go on.</summary>
    NoResume,
}
