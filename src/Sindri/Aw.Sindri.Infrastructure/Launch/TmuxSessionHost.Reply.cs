using System.Collections.Concurrent;
using System.ComponentModel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class TmuxSessionHost
{
    // why: Codex reads an Enter that follows typed text at once as part of a paste, so it adds a new line and submits nothing
    private static readonly TimeSpan _submitPause = TimeSpan.FromMilliseconds(500);
    private static readonly Func<ValueTask<bool>> _always = static () => ValueTask.FromResult(true);
    private static readonly Func<bool> _notKnown = static () => false;

    // why: text and Enter are two tmux calls with a pause between, and what another caller types in it is submitted with them as one message (issue 5823)
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _typing = new(StringComparer.Ordinal);

    // The session's command is exec'ed (TmuxLaunchScript), so no shell is behind the agent: when it exits, the pane is dead and takes no input.
    internal async ValueTask<TerminalInput> Input(HostRef host, CancellationToken cancellationToken)
    {
        try
        {
            var asked = await Run(["display-message", "-p", "-t", OptionTarget(host), "#{pane_in_mode} #{pane_dead}"], cancellationToken, _callBudget).ConfigureAwait(false);
            return asked.ExitCode == 0 ? Said(asked.Output.Trim()) : IsGone(asked.Error) ? TerminalInput.Missing : TerminalInput.Unknown;
        }
        catch (Win32Exception)
        {
            return TerminalInput.Unknown;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TerminalInput.Unknown;
        }
    }

    // "in a mode" and "dead"; tmux answers with empty fields and exit code 0 when the session does not exist
    private static TerminalInput Said(string fields) => fields.Split(' ') switch
    {
        [""] => TerminalInput.Missing,
        [_, "1"] => TerminalInput.Ended,
        ["0", "0"] => TerminalInput.Ready,
        [_, "0"] => TerminalInput.Scrolled,
        _ => TerminalInput.Unknown,
    };

    /// <summary>Whether a line is being typed into the session now.</summary>
    /// <param name="host">The session.</param>
    /// <returns>True from the first key until the last.</returns>
    internal bool Typing(HostRef host) => _typing.TryGetValue(OptionTarget(host), out var pane) && pane.CurrentCount == 0;

    // waits for the line being typed, then keeps every other one out until the result is disposed
    private async ValueTask<IDisposable> Keyboard(HostRef host, CancellationToken cancellationToken)
    {
        var pane = _typing.GetOrAdd(OptionTarget(host), static _ => new SemaphoreSlim(1, 1));
        await pane.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Release(pane);
    }

    private sealed class Release(SemaphoreSlim pane) : IDisposable
    {
        public void Dispose() => pane.Release();
    }

    /// <summary>Whether the input box of Claude Code or Codex shows, is empty and has the lowest mark on the screen.</summary>
    /// <param name="host">The session.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>False also when the screen can't be read.</returns>
    internal async ValueTask<bool> ShowsEmptyBox(HostRef host, CancellationToken cancellationToken) =>
        await Screen(host, cancellationToken).ConfigureAwait(false) is { } styled && PromptScreen.Read(styled) is var now
        && ((now is { Typed.Length: 0 } && AgentInputBox.MarksBox(now.Text)) || AgentInputBox.ShowsEmptyCodex(now.Text, PromptScreen.Undimmed(styled)));

    internal async ValueTask<bool> ShowsIdlePrompt(HostRef host, string provider, CancellationToken cancellationToken) =>
        !Typing(host) && await Screen(host, cancellationToken).ConfigureAwait(false) is { } styled && AgentInputBox.IdlePrompt(styled, provider);

    /// <summary>Whether the agent has drawn an input box or a list to pick from.</summary>
    /// <param name="host">The session.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>False also when the screen can't be read.</returns>
    internal async ValueTask<bool> ShowsBoxOrQuestion(HostRef host, CancellationToken cancellationToken) =>
        await Screen(host, cancellationToken).ConfigureAwait(false) is { } styled && PromptScreen.Read(styled).Text is var text
        && (AgentInputBox.Find(text.Split('\n')) is not null || AgentInputBox.AsksToPick(text));

    /// <summary>Whether a typed line stands in the agent's input box.</summary>
    /// <param name="host">The session.</param>
    /// <param name="line">The line.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>False also when no box can be read.</returns>
    internal async ValueTask<bool> BoxHolds(HostRef host, string line, CancellationToken cancellationToken) =>
        await Screen(host, cancellationToken).ConfigureAwait(false) is { } styled && AgentInputBox.Holds(PromptScreen.Read(styled).Text, line) == true;

    // mayType is asked right before the text and again before Enter: a session's name alone doesn't say which agent runs in it by then.
    // idle says whether the agent's turn is known to be over; without it no Escape is pressed.
    internal async ValueTask<CardReplySend> SendReply(HostRef host, string line, CancellationToken cancellationToken, Func<ValueTask<bool>>? mayType = null, Func<bool>? idle = null)
    {
        using var keyboard = await Keyboard(host, cancellationToken).ConfigureAwait(false);
        if (await Input(host, cancellationToken).ConfigureAwait(false) != TerminalInput.Ready)
        {
            return CardReplySend.Refused;
        }

        var sent = await TypeThenEnter(line, Prompt(host, mayType ?? _always, idle ?? _notKnown, cancellationToken), cancellationToken).ConfigureAwait(false);
        return sent.Sent == CardReplySend.Sent ? await ReadBack(host, line, sent.Shown, cancellationToken).ConfigureAwait(false) : sent.Sent;
    }

    // Sent: the input box showed the text and shows without it now. Unknown: it still holds it. Unchecked: no box to read before Enter or now (a dialog, another agent's layout).
    private async ValueTask<CardReplySend> ReadBack(HostRef host, string line, bool shown, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_submitPause, _clock, cancellationToken).ConfigureAwait(false);
            return (await Screen(host, cancellationToken).ConfigureAwait(false) is { } screen ? AgentInputBox.Holds(PromptScreen.Read(screen).Text, line) : null) switch
            {
                true => CardReplySend.Unknown,
                false when shown => CardReplySend.Sent,
                _ => CardReplySend.Unchecked,
            };
        }
        catch (OperationCanceledException)
        {
            return CardReplySend.Unchecked;
        }
    }

    // the screen with its styles, or null when it can't be read
    private async ValueTask<string?> Screen(HostRef host, CancellationToken cancellationToken)
    {
        try
        {
            var shown = await Run(["capture-pane", "-e", "-p", "-t", OptionTarget(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            return shown.ExitCode == 0 ? shown.Output : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private PromptTerminal Prompt(HostRef host, Func<ValueTask<bool>> mayType, Func<bool> idle, CancellationToken cancellationToken) => new(
        () => Screen(host, cancellationToken),
        async text => await mayType().ConfigureAwait(false) && (await Run(["send-keys", "-t", OptionTarget(host), "-l", "--", text], cancellationToken, _callBudget).ConfigureAwait(false)).ExitCode == 0,
        async key => await mayType().ConfigureAwait(false) && (await Run(["send-keys", "-t", OptionTarget(host), key], cancellationToken, _callBudget).ConfigureAwait(false)).ExitCode == 0,
        async () => await Task.Delay(_submitPause, _clock, cancellationToken).ConfigureAwait(false),
        idle);

    // Shown: the input box showed the line before Enter.
    private readonly record struct Typed(CardReplySend Sent, bool Shown);

    // Refused, Asking, Draft and NoLetters: the line was not typed. NotEntered: it stands in the input box. Unknown: it may be in the input box and was maybe not submitted.
    private static async ValueTask<Typed> TypeThenEnter(string line, PromptTerminal prompt, CancellationToken cancellationToken)
    {
        // why: tmux reads a trailing ';' as its own command separator
        var literal = line.EndsWith(';') ? line[..^1] + "\\;" : line;
        var textTyped = false;
        try
        {
            var ready = await Ready(prompt).ConfigureAwait(false);
            if (ready.Hindrance is { } hindrance)
            {
                return new(hindrance, Shown: false);
            }

            if (!await prompt.Type(literal).ConfigureAwait(false))
            {
                return new(CardReplySend.Refused, Shown: false);
            }

            textTyped = true;
            // why: letters that the prompt took as commands are not in the box, and an Enter would only hide that (issue 7089)
            var shows = await AgentPrompt.Shows(prompt, line, ready.Boxed, ready.Before).ConfigureAwait(false);
            if (shows == false)
            {
                return new(await AgentPrompt.Unentered(prompt, line, ready.Boxed).ConfigureAwait(false), Shown: false);
            }

            var entered = await prompt.Press("Enter").ConfigureAwait(false);
            return new(entered ? CardReplySend.Sent : CardReplySend.Unknown, Shown: shows == true);
        }
        catch (Win32Exception)
        {
            return new(CardReplySend.Unknown, Shown: false);
        }
        catch (OperationCanceledException) when (textTyped || !cancellationToken.IsCancellationRequested)
        {
            return new(CardReplySend.Unknown, Shown: false);
        }
    }
}
