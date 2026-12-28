using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Types into the Mate's terminal (issue 5668): its tmux session the way a card reply is typed, or its Rex block with `rex send` and `rex send-key`.
/// It asks right before the text and before Enter whether the meant process is still there. It types nothing when the screen shows that Enter would pick an option; a screen it
/// can't read stops the typing in Rex, not in tmux. tmux reads the screen again right before Enter. It calls a message delivered only when the input box shows without it.
/// </summary>
/// <param name="tmux">The tmux host.</param>
/// <param name="rexCli">Runs `rex`.</param>
/// <param name="processes">The processes that run now.</param>
/// <param name="clock">Times the pauses.</param>
/// <param name="start">Whether the Mate has reported its start.</param>
internal sealed class MateTerminal(TmuxSessionHost tmux, RexCli rexCli, IProcessTable processes, TimeProvider clock, IMateStartReport start) : IMateTerminal
{
    // why: an agent reads an Enter right after typed text as part of a paste, and submits nothing
    private static readonly TimeSpan _submitPause = TimeSpan.FromMilliseconds(500);
    private readonly SessionTyping _own = new(tmux, processes);

    public async ValueTask<bool> IsThere(MateTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Rex is { } block)
        {
            // why: Rex doesn't name a block's process, but the process itself carries its block, and Rex gives a restarted Mate another one
            return Table(cancellationToken).Any(p => p.Pid == target.Pid && p.StartTicks == target.StartTicks)
                && processes.Environment(target.Pid).TryGetValue("REX_BLOCK", out var inside) && string.Equals(inside, block.Block, StringComparison.Ordinal);
        }

        return await _own.IsThere(MateSession.Name, target.Pid, target.StartTicks, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<MateSend> Send(MateTarget target, string line, CancellationToken cancellationToken)
    {
        // why: Sindri types to the Mate only after it has started
        if (!start.Started())
        {
            return MateSend.Starting;
        }

        return target.Rex is { } block
            ? await ToRex(target, block, line, cancellationToken).ConfigureAwait(false)
            : await _own.Type(new TypingTarget(MateSession.Name, target.Pid, target.StartTicks), line, careful: null, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<MateSend> ToRex(MateTarget target, MateRexBlock block, string line, CancellationToken cancellationToken)
    {
        if (rexCli.Locate() is not { } rex || await Screen(rex, block, cancellationToken).ConfigureAwait(false) is not { } before)
        {
            return MateSend.Refused;
        }

        if (AgentInputBox.AsksToPick(before))
        {
            return MateSend.Asking;
        }

        if (!await IsThere(target, cancellationToken).ConfigureAwait(false))
        {
            return MateSend.Refused;
        }

        // why: from the first key on, a call that fails or times out may have typed something
        if (await Call(rex, RexArgv.Send(block.Session, block.Block), line, cancellationToken).ConfigureAwait(false) is null)
        {
            return MateSend.Uncertain;
        }

        await Task.Delay(_submitPause, clock, cancellationToken).ConfigureAwait(false);
        if (!await MayEnter(target, rex, (block, before, line), cancellationToken).ConfigureAwait(false)
            || await Call(rex, RexArgv.SendKey(block.Session, block.Block, "Enter"), standardInput: null, cancellationToken).ConfigureAwait(false) is null)
        {
            return MateSend.Uncertain;
        }

        await Task.Delay(_submitPause, clock, cancellationToken).ConfigureAwait(false);
        return (await Screen(rex, block, cancellationToken).ConfigureAwait(false) is { } after ? AgentInputBox.Holds(after, line) : null) switch
        {
            true => MateSend.Uncertain,
            false => MateSend.Delivered,
            null => MateSend.Sent,
        };
    }

    // why: a question can appear during the pause, so the screen is read again directly before Enter; one that can't be read stops nothing
    private async ValueTask<bool> MayEnter(MateTarget target, RexBinary rex, (MateRexBlock Block, string Before, string Line) typed, CancellationToken cancellationToken) =>
        await IsThere(target, cancellationToken).ConfigureAwait(false)
        && !(await Screen(rex, typed.Block, cancellationToken).ConfigureAwait(false) is { } now && AgentInputBox.AsksToPick(now, typed.Before, typed.Line));

    private IReadOnlyList<ProcessEntry> Table(CancellationToken cancellationToken) => processes.Read(cancellationToken) is { IsSuccess: true } read ? read.Value : [];

    // `rex capture` gives the screen with its colors; the end of it holds the input box
    private async ValueTask<string?> Screen(RexBinary rex, MateRexBlock block, CancellationToken cancellationToken) =>
        await Call(rex, RexArgv.Capture(block.Session, block.Block), standardInput: null, cancellationToken).ConfigureAwait(false) is { } captured
            ? string.Join('\n', PreviewRules.Of(captured, dropped: false).Lines)
            : null;

    // the runner is synchronous: its calls leave the caller's thread
    private Task<string?> Call(RexBinary rex, string[] arguments, string? standardInput, CancellationToken cancellationToken) =>
        Task.Run(() => rexCli.Call(rex, arguments, standardInput, cancellationToken), cancellationToken);
}
