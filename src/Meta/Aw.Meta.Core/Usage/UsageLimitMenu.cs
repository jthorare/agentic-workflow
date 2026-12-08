namespace Aw.Meta.Core.Usage;

/// <summary>Finds the menu Claude Code shows in a lane's pane when a per-model usage limit hits ("What do you want to do?" with "Stop and wait for limit to reset" as its first choice).</summary>
public static class UsageLimitMenu
{
    /// <summary>Whether the pane text shows the usage-limit menu.</summary>
    /// <param name="capture">What the pane shows.</param>
    /// <returns>True while the menu is open.</returns>
    public static bool IsShown(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        throw new NotSupportedException("red: the usage-limit menu matcher is not written yet");
    }
}
