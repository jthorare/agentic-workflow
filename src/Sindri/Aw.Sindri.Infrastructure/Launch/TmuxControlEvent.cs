namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What a tmux control-mode client said.</summary>
internal abstract record TmuxControlEvent
{
    /// <summary>The answer to one command. Not <paramref name="Ok"/> for a tmux error or a reply over the line limit. <paramref name="Ours"/> is false for the block tmux opens the attach with.</summary>
    internal sealed record Reply(bool Ok, bool Ours, IReadOnlyList<string> Lines) : TmuxControlEvent;

    /// <summary>A pane wrote something. The bytes are not kept: the screen is read with capture-pane.</summary>
    internal sealed record Output(string Pane) : TmuxControlEvent;

    /// <summary>tmux stopped sending a pane's output because this client fell behind.</summary>
    internal sealed record Paused(string Pane) : TmuxControlEvent;

    /// <summary>The client is on a session: told once the attach is done, and again if tmux moves the client to another one.</summary>
    internal sealed record Attached(string Session) : TmuxControlEvent;

    /// <summary>The client was detached or the session went away.</summary>
    internal sealed record Exited : TmuxControlEvent;
}
