using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Types into the Mate's terminal (issue 5668): its tmux session the way a card reply is typed, or its Rex block with `rex send` and `rex send-key`.
/// Either way it looks at the screen first and types nothing when Enter would pick an option, and it calls a message delivered only when the input box shows without it.
/// </summary>
/// <param name="tmux">The tmux host.</param>
/// <param name="runner">Runs `rex`.</param>
/// <param name="environment">Reads an environment variable (PATH).</param>
/// <param name="clock">Times the pauses.</param>
/// <param name="systemFolders">The folders after the inherited PATH; null: <see cref="RexCli.SystemFolders"/> (a test passes none).</param>
internal sealed class MateTerminal(TmuxSessionHost tmux, IToolRunner runner, Func<string, string?> environment, TimeProvider clock, IReadOnlyList<string>? systemFolders = null) : IMateTerminal
{
    // why: an agent reads an Enter right after typed text as part of a paste, and submits nothing
    private static readonly TimeSpan _submitPause = TimeSpan.FromMilliseconds(500);

    private readonly RexCli _cli = new(runner, environment, systemFolders);

    public async ValueTask<MateSend> Send(MateRexBlock? rex, string line, CancellationToken cancellationToken) =>
        rex is { } block
            ? await ToRex(block, line, cancellationToken).ConfigureAwait(false)
            : await tmux.SendReply(new HostRef(HostKind.Tmux, MateSession.Name), line, cancellationToken).ConfigureAwait(false) switch
            {
                CardReplySend.Refused => MateSend.Refused,
                CardReplySend.Asking => MateSend.Asking,
                CardReplySend.Sent => MateSend.Delivered,
                CardReplySend.Unchecked => MateSend.Sent,
                CardReplySend.Unknown => MateSend.Uncertain,
                _ => MateSend.Uncertain,
            };

    private async ValueTask<MateSend> ToRex(MateRexBlock block, string line, CancellationToken cancellationToken)
    {
        if (_cli.Locate() is not { } rex || await Screen(rex, block, cancellationToken).ConfigureAwait(false) is not { } before)
        {
            return MateSend.Refused;
        }

        if (AgentInputBox.AsksToPick(before))
        {
            return MateSend.Asking;
        }

        // why: from the first key on, a call that fails or times out may have typed something
        if (await Call(rex, RexArgv.Send(block.Session, block.Block), line, cancellationToken).ConfigureAwait(false) is null)
        {
            return MateSend.Uncertain;
        }

        await Task.Delay(_submitPause, clock, cancellationToken).ConfigureAwait(false);
        if (await Call(rex, RexArgv.SendKey(block.Session, block.Block, "Enter"), standardInput: null, cancellationToken).ConfigureAwait(false) is null)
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

    // `rex capture` gives the screen with its colors; the end of it holds the input box
    private async ValueTask<string?> Screen(RexBinary rex, MateRexBlock block, CancellationToken cancellationToken) =>
        await Call(rex, RexArgv.Capture(block.Session, block.Block), standardInput: null, cancellationToken).ConfigureAwait(false) is { } captured
            ? string.Join('\n', PreviewRules.Of(captured, dropped: false).Lines)
            : null;

    // the runner is synchronous: its calls leave the caller's thread
    private Task<string?> Call(RexBinary rex, string[] arguments, string? standardInput, CancellationToken cancellationToken) =>
        Task.Run(() => _cli.Call(rex, arguments, standardInput, cancellationToken), cancellationToken);
}
