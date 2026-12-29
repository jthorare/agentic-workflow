using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>Typing into an open Rex block (<see cref="RexBlockStream"/>, continued).</summary>
internal sealed partial class RexBlockStream
{
    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> SendKey(string key, CancellationToken cancellationToken)
    {
        var named = TerminalKeys.Check(key);
        return named.IsError ? named : await Typed(c => c.Key(key, cancellationToken), RexArgv.SendKey(facts.Session, block, key), standardInput: null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> SendText(string text, CancellationToken cancellationToken)
    {
        if (Encoding.UTF8.GetByteCount(text) > 4096)
        {
            return SindriErrors.InvalidInput.With("Typed text is over 4 KiB");
        }

        return text.Length == 0 && !ReadOnly ? Unit.Value : await Typed(c => c.Type(text, cancellationToken), RexArgv.Send(facts.Session, block), text, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Paste(string text, CancellationToken cancellationToken)
    {
        if (Encoding.UTF8.GetByteCount(text) > 256 * 1024)
        {
            return SindriErrors.InvalidInput.With("A paste is over 256 KiB");
        }

        // `rex send` has no bracketed paste: without the connection a paste is typed text
        return await Typed(c => c.Paste(text, cancellationToken), RexArgv.Send(facts.Session, block), text, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Resize(HostSize size, CancellationToken cancellationToken)
    {
        if (size.Cols is < 20 or > 400 || size.Rows is < 5 or > 200)
        {
            return ValueTask.FromResult<Result<Unit>>(SindriErrors.InvalidInput.With("A size is 20 to 400 columns and 5 to 200 rows"));
        }

        _view.Resize(size);   // only how Sindri draws changes: Rex owns the block's size
        return Shown();
    }

    /// <summary>
    /// One typing call, over the connection when there is one. What Rex refused there is tried with the CLI; what went out without an answer is not, because it may have been typed.
    /// A read-only preview refuses it before Rex is asked; a call the CLI's Rex refuses is SND-AGENT-016, like a tmux pane that went away.
    /// </summary>
    private async ValueTask<Result<Unit>> Typed(Func<RexBlockControl, Task<RexReply>> direct, string[] arguments, string? standardInput, CancellationToken cancellationToken)
    {
        if (ReadOnly)
        {
            return SindriErrors.RexUnavailable.With("Sindri shows this Rex block read-only: it is not a live agent block (fix: Open in Rex and type there)");
        }

        _view.ScrollTo(0);
        var reply = control is { Open: true } ? await direct(control).ConfigureAwait(false) : RexReply.Refused;
        if (reply.Outcome == RexOutcome.Lost)
        {
            return SindriErrors.AgentPaneUnknown.With("Rex took the text and did not answer");
        }

        if (!reply.Answered && await Task.Run(() => cli.Call(rex, arguments, standardInput, cancellationToken), cancellationToken).ConfigureAwait(false) is null)
        {
            return SindriErrors.AgentPaneGone.With("rex refused the call");
        }

        Chase();
        return Unit.Value;
    }

    // Capture right away instead of at the next tick, and look for the echo after it.
    private void Chase()
    {
        _ = Interlocked.Increment(ref _keys);
        Look();
    }

    private ValueTask<Result<Unit>> Shown()
    {
        _ = _wake.Writer.TryWrite(item: true);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }
}
