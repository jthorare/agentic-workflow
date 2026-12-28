namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The session a terminal shows.</summary>
/// <param name="Provider">The agent.</param>
/// <param name="Id">The session's id.</param>
internal sealed record WallTarget(string Provider, string Id)
{
    /// <summary>Gets a value indicating whether Sindri reads this agent's transcript, so there is a chat with it.</summary>
    internal bool KeepsTalk => string.Equals(Provider, "claude-code", StringComparison.Ordinal) || string.Equals(Provider, "codex", StringComparison.Ordinal);
}
