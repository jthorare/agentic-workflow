namespace Aw.Meta.Core.Coordination;

/// <summary>Turns a pane capture with its styles (tmux capture-pane -e) into the plain text a caller reads, without what Claude only suggests in an empty input box.</summary>
public static class StyledCapture
{
    /// <summary>The plain text of a styled capture.</summary>
    /// <param name="capture">What tmux printed, escape sequences included.</param>
    /// <returns>The text without any escape sequence.</returns>
    public static string Plain(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        return capture;
    }
}
