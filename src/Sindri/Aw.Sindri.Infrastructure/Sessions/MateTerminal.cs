using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Types into the Mate's terminal (issue 5668): its tmux session the way a card reply is typed, or its Rex block with `rex send` and `rex send-key`.
/// It asks right before the text and before Enter whether the meant process is still there. It types nothing when the screen shows that Enter would pick an option; a screen it
/// can't read stops the typing in Rex, not in tmux. It calls a message delivered only when the input box showed it before Enter and shows without it after.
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
    private static readonly HostRef _session = new(HostKind.Tmux, MateSession.Name);

    public async ValueTask<bool> IsThere(MateTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Rex is { } block)
        {
            // why: Rex doesn't name a block's process, but the process itself carries its block, and Rex gives a restarted Mate another one
            return Table(cancellationToken).Any(p => p.Pid == target.Pid && p.StartTicks == target.StartTicks)
                && processes.Environment(target.Pid).TryGetValue("REX_BLOCK", out var inside) && string.Equals(inside, block.Block, StringComparison.Ordinal);
        }

        return await tmux.PanePid(_session, cancellationToken).ConfigureAwait(false) is { } pane && PreviewRules.InPane(target.Pid, target.StartTicks, pane, Table(cancellationToken));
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
            : Of(await tmux.SendReply(_session, line, cancellationToken, () => IsThere(target, cancellationToken)).ConfigureAwait(false));
    }

    internal static MateSend Of(CardReplySend sent) => sent switch
    {
        CardReplySend.Refused => MateSend.Refused,
        CardReplySend.Asking => MateSend.Asking,
        CardReplySend.Draft => MateSend.Draft,
        CardReplySend.NoLetters => MateSend.NoLetters,
        CardReplySend.Sent => MateSend.Delivered,
        CardReplySend.Unchecked => MateSend.Sent,
        CardReplySend.Unknown => MateSend.Uncertain,
        CardReplySend.NotEntered => MateSend.NotEntered,
        _ => MateSend.Uncertain,
    };

    private async ValueTask<MateSend> ToRex(MateTarget target, MateRexBlock block, string line, CancellationToken cancellationToken)
    {
        if (rexCli.Locate() is not { } rex || await Screen(rex, block, cancellationToken).ConfigureAwait(false) is not { } before)
        {
            return MateSend.Refused;
        }

        var prompt = Prompt(rex, target, block, cancellationToken);
        var ready = await AgentPrompt.Ready(prompt, before).ConfigureAwait(false);
        if (ready.Hindrance is { } hindrance)
        {
            return Of(hindrance);
        }

        if (!await IsThere(target, cancellationToken).ConfigureAwait(false))
        {
            return MateSend.Refused;
        }

        // why: from the first key on, a call that fails or times out may have typed something
        if (!await prompt.Type(line).ConfigureAwait(false))
        {
            return MateSend.Uncertain;
        }

        return await Enter(prompt, line, ready).ConfigureAwait(false);
    }

    // Enter goes only into a box that can hold the line
    private static async ValueTask<MateSend> Enter(PromptTerminal prompt, string line, PromptState ready)
    {
        var shows = await AgentPrompt.Shows(prompt, line, ready.Boxed, ready.Before).ConfigureAwait(false);
        if (shows == false)
        {
            return Of(await AgentPrompt.Unentered(prompt, line, ready.Boxed).ConfigureAwait(false));
        }

        if (!await prompt.Press("Enter").ConfigureAwait(false))
        {
            return MateSend.Uncertain;
        }

        await prompt.Pause().ConfigureAwait(false);
        return (await prompt.Screen().ConfigureAwait(false) is { } after ? AgentInputBox.Holds(PromptScreen.Read(after).Text, line) : null) switch
        {
            true => MateSend.Uncertain,
            false when shows == true => MateSend.Delivered,
            _ => MateSend.Sent,
        };
    }

    private PromptTerminal Prompt(RexBinary rex, MateTarget target, MateRexBlock block, CancellationToken cancellationToken) => new(
        () => Screen(rex, block, cancellationToken),
        async text => await IsThere(target, cancellationToken).ConfigureAwait(false) && await Call(rex, RexArgv.Send(block.Session, block.Block), text, cancellationToken).ConfigureAwait(false) is not null,
        async key => await IsThere(target, cancellationToken).ConfigureAwait(false) && await Call(rex, RexArgv.SendKey(block.Session, block.Block, key), standardInput: null, cancellationToken).ConfigureAwait(false) is not null,
        async () => await Task.Delay(_submitPause, clock, cancellationToken).ConfigureAwait(false),
        static () => false);   // why: nothing says here whether the Mate's turn is over, so it never gets an Escape

    private IReadOnlyList<ProcessEntry> Table(CancellationToken cancellationToken) => processes.Read(cancellationToken) is { IsSuccess: true } read ? read.Value : [];

    // `rex capture` gives the screen with its colors; the end of it holds the input box
    private async ValueTask<string?> Screen(RexBinary rex, MateRexBlock block, CancellationToken cancellationToken) =>
        await Call(rex, RexArgv.Capture(block.Session, block.Block), standardInput: null, cancellationToken).ConfigureAwait(false);

    // the runner is synchronous: its calls leave the caller's thread
    private Task<string?> Call(RexBinary rex, string[] arguments, string? standardInput, CancellationToken cancellationToken) =>
        Task.Run(() => rexCli.Call(rex, arguments, standardInput, cancellationToken), cancellationToken);
}
