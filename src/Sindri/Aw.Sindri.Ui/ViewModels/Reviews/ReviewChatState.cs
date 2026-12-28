namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Where the review chat of a PR stands (#5525 R3).</summary>
internal enum ReviewChatState
{
    /// <summary>No agent runs for this PR: the pane offers Start.</summary>
    Idle = 0,

    /// <summary>Sindri is starting the agent.</summary>
    Starting = 1,

    /// <summary>An agent session is attached: the terminal shows and the input sends.</summary>
    Live = 2,

    /// <summary>The start failed: the pane says why and offers Start again.</summary>
    Failed = 3,
}
