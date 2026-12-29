using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>What the card's "Jump to it", "Copy resume command" and "Remove worktree" do, as the page that shows the terminal can do it (issue 6404).</summary>
/// <param name="Jump">Brings the session to the person; null when it did, else why not.</param>
/// <param name="Clipboard">Where the resume command goes; null on a page that offers none.</param>
/// <param name="ResumeOf">The resume command of a session ref, for a target that came without one.</param>
/// <param name="WorktreeOf">The act id that removes the worktree of a session ref; empty or null when it has none of its own.</param>
/// <param name="RemoveWorktree">Removes the worktree of an act id; null when it did, else why not.</param>
internal sealed record TerminalCardActs(Func<TerminalTarget, CancellationToken, Task<string?>> Jump, IClipboard? Clipboard = null, Func<string, string?>? ResumeOf = null,
    Func<string, string?>? WorktreeOf = null, Func<string, CancellationToken, Task<string?>>? RemoveWorktree = null)
{
    /// <summary>The jump every page can make: ask Rex for the target's block, else for its session.</summary>
    /// <param name="api">The API.</param>
    /// <param name="url">The control plane's address, or null while it is not known.</param>
    /// <returns>The jump.</returns>
    internal static Func<TerminalTarget, CancellationToken, Task<string?>> Rex(ISindriApi api, Func<Uri?> url) => async (target, cancellationToken) =>
    {
        if (url() is not { } at)
        {
            return Labels.SindriNotRunningForRex;
        }

        var focused = target.RexBlock.Length > 0
            ? await api.FocusRex(at, target.RexBlock, cancellationToken).ConfigureAwait(true)
            : await api.FocusRexSession(at, target.JumpSession.Length > 0 ? target.JumpSession : target.Key, cancellationToken).ConfigureAwait(true);
        return focused.IsError ? Labels.BoardRexFailed(focused.Error) : null;
    };

    /// <summary>The remove of an ended session's own worktree. The server never forces it, so a tree with changes stays and the answer says so.</summary>
    /// <param name="api">The API.</param>
    /// <param name="url">The control plane's address, or null while it is not known.</param>
    /// <returns>The remove.</returns>
    internal static Func<string, CancellationToken, Task<string?>> Remover(ISindriApi api, Func<Uri?> url) => async (actId, cancellationToken) =>
    {
        if (url() is not { } at)
        {
            return Labels.WorktreeRemoveFailed;
        }

        var removed = await api.RemoveSessionWorktree(at, actId, cancellationToken).ConfigureAwait(true);
        return removed.IsError ? Labels.WorktreeRefused(Labels.WorktreeRemoveFailed, removed.Error) : null;
    };
}
