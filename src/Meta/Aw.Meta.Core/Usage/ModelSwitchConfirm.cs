namespace Aw.Meta.Core.Usage;

/// <summary>Finds the confirm Claude Code shows after /model in a session with history ("Switching to Opus 5.5 means the full history gets re-read").</summary>
public static class ModelSwitchConfirm
{
    /// <summary>Whether the pane text shows the confirm.</summary>
    /// <param name="capture">What the pane shows.</param>
    /// <returns>True while the confirm is open.</returns>
    public static bool IsShown(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        throw new NotSupportedException("red: the model-switch confirm matcher is not written yet");
    }

    /// <summary>Whether the cursor is on "1. Yes, switch to ...".</summary>
    /// <param name="capture">What the pane shows.</param>
    /// <returns>True when Enter would accept the switch.</returns>
    public static bool YesSelected(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        throw new NotSupportedException("red: the model-switch confirm matcher is not written yet");
    }
}
