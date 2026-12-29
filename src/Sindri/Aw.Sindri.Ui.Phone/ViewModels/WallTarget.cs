namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The session a terminal shows.</summary>
/// <param name="Provider">The agent.</param>
/// <param name="Id">The session's id.</param>
internal sealed record WallTarget(string Provider, string Id)
{
    /// <summary>Gets what proves the agent under its own id, for a stand-in one; null when nothing does.</summary>
    internal SameAgent? Proof { get; init; }

    /// <summary>Gets a value indicating whether Sindri reads this agent's transcript, so there is a chat with it.</summary>
    internal bool KeepsTalk => string.Equals(Provider, "claude-code", StringComparison.Ordinal) || string.Equals(Provider, "codex", StringComparison.Ordinal);

    /// <summary>Gets a value indicating whether a chat route finds it: a name made from a launch is only a terminal's, and one made from a process goes away.</summary>
    internal bool HasChat => KeepsTalk && LaunchId is null && !Id.StartsWith("pid-", StringComparison.Ordinal);

    /// <summary>Gets the launch this name is made from ('snd-' and its id), or null.</summary>
    internal string? LaunchId => Id.StartsWith("snd-", StringComparison.Ordinal) ? Id["snd-".Length..] : null;
}
