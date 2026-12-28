using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Gets an agent's prompt ready for a line, and checks that the line arrived before Enter is pressed (issue 7089). Claude Code can use vim keys: in normal and visual mode a letter is a
/// command, so a typed line vanishes. Its screen names insert and visual mode only.
/// </summary>
internal static class AgentPrompt
{
    // the second letter is for a hidden mode name: the first one leaves normal mode and shows nothing
    private const int Letters = 2;
    private const int Looks = 4;
    private const string Insert = "i";

    /// <summary>Looks at the screen and leaves the prompt taking letters. A draft is never touched.</summary>
    /// <param name="terminal">The agent's terminal.</param>
    /// <param name="styled">Its screen now, with the styles, or null when it can't be read.</param>
    /// <returns>Whether a line may be typed. A screen with no Claude Code prompt on it stops nothing, one that can't be read is refused for now.</returns>
    internal static async ValueTask<PromptState> Ready(PromptTerminal terminal, string? styled)
    {
        if (styled is null)
        {
            return new(CardReplySend.Refused, Boxed: false);
        }

        var screen = PromptScreen.Read(styled);
        if (AgentInputBox.AsksToPick(screen.Text))
        {
            return new(CardReplySend.Asking, Boxed: false);
        }

        if (screen.Typed is not { } draft)
        {
            return new(DraftsInCodex(screen.Text, styled) ? CardReplySend.Draft : null, Boxed: false, screen.Text);
        }

        return new(draft.Length > 0 ? CardReplySend.Draft : await TakesLetters(terminal, screen.Mode).ConfigureAwait(false), Boxed: true);
    }

    // why: what was already said has the same mark as Codex's box, so a box must show first
    private static bool DraftsInCodex(string screen, string styled) =>
        AgentInputBox.ShowsBox(screen) && AgentInputBox.HoldsCodexDraft(screen, PromptScreen.Undimmed(styled));

    /// <summary>Waits until the input box shows the line.</summary>
    /// <param name="terminal">The agent's terminal.</param>
    /// <param name="line">The line that was typed.</param>
    /// <param name="boxed">Whether Claude Code's input box showed before the line was typed.</param>
    /// <param name="before">The screen's text before the line was typed, which tells a box without a frame from a list.</param>
    /// <returns>True when it shows, false when the box doesn't show it or the mark stands on something else, null when the agent has no box that can be read.</returns>
    internal static async ValueTask<bool?> Shows(PromptTerminal terminal, string line, bool boxed = false, string? before = null)
    {
        bool? shows = null;
        for (var look = 0; look < Looks && shows != true; look++)
        {
            await terminal.Pause().ConfigureAwait(false);
            if (await terminal.Screen().ConfigureAwait(false) is not { } styled)
            {
                continue;   // a capture can fail once
            }

            var screen = PromptScreen.Read(styled).Text;
            if (AgentInputBox.MarksAnother(screen, line))
            {
                return false;
            }

            // why: nothing says here which agent it is, and no readable box means Enter, so every box without a frame is checked like Codex's
            shows = terminal.Careful is { } careful ? careful.Shows(styled, line) : AgentInputBox.Shows(screen, before, line, codex: true);
            if (shows is null && !boxed)
            {
                return null;
            }
        }

        return boxed || terminal.Careful is not null ? shows == true : shows;   // why: the careful way needs a box that shows the line
    }

    /// <summary>What became of a line that got no Enter, because the box did not surely show it.</summary>
    /// <param name="terminal">The agent's terminal.</param>
    /// <param name="line">The line that was typed.</param>
    /// <param name="boxed">Whether Claude Code's input box showed before the line was typed.</param>
    /// <returns>NotEntered when the line stands there and only the proof is missing that it is a box. Unknown otherwise, and for the careful way, which has its own words.</returns>
    internal static async ValueTask<CardReplySend> Unentered(PromptTerminal terminal, string line, bool boxed) =>
        !boxed && terminal.Careful is null && await terminal.Screen().ConfigureAwait(false) is { } styled && AgentInputBox.StandsUnframed(PromptScreen.Read(styled).Text, line)
            ? CardReplySend.NotEntered
            : CardReplySend.Unknown;

    // null when letters are text now and the box is empty
    private static async ValueTask<CardReplySend?> TakesLetters(PromptTerminal terminal, PromptMode mode)
    {
        if (mode == PromptMode.Insert)
        {
            return null;
        }

        // why: Escape leaves visual mode, and it stops an agent that works, so it is pressed for a named visual mode and an ended turn only
        if (mode == PromptMode.Visual)
        {
            if (!terminal.Idle())
            {
                return CardReplySend.NoLetters;
            }

            if (!await terminal.Press("Escape").ConfigureAwait(false))
            {
                return CardReplySend.Refused;
            }

            if (await After(terminal).ConfigureAwait(false) is not { Typed.Length: 0, Mode: not PromptMode.Visual })
            {
                return CardReplySend.NoLetters;
            }
        }

        return await Probe(terminal).ConfigureAwait(false);
    }

    // why: normal mode shows nothing on the screen, and neither does a prompt without vim keys; an i tells them apart, and the box is empty here
    private static async ValueTask<CardReplySend?> Probe(PromptTerminal terminal)
    {
        for (var letters = 1; ; letters++)
        {
            if (!await terminal.Type(Insert).ConfigureAwait(false))
            {
                return CardReplySend.Refused;
            }

            var now = await Drawn(terminal).ConfigureAwait(false);
            if (letters == Letters || Drew(now) || now?.Typed is null)
            {
                return await Settled(terminal, now, letters).ConfigureAwait(false);
            }
        }
    }

    private static async ValueTask<CardReplySend?> Settled(PromptTerminal terminal, PromptScreen? now, int letters)
    {
        if (letters == 1 && now is { Typed.Length: 0, Mode: PromptMode.Insert })
        {
            return null;   // the only letter left normal mode
        }

        var hindrance = await Erase(terminal, now?.Typed ?? string.Empty, letters).ConfigureAwait(false);
        return hindrance is null && !Drew(now) ? CardReplySend.NoLetters : hindrance;
    }

    // whether the box shows that a letter did something
    private static bool Drew(PromptScreen? now) => now is { Typed.Length: > 0 } or { Typed: not null, Mode: PromptMode.Insert };

    // The screen once it shows what the letter did: a loaded computer draws late, and a capture can fail.
    private static async ValueTask<PromptScreen?> Drawn(PromptTerminal terminal)
    {
        var now = await After(terminal).ConfigureAwait(false);
        for (var look = 1; look < Looks && !Drew(now); look++)
        {
            now = await After(terminal).ConfigureAwait(false);
        }

        return now;
    }

    // Takes Sindri's own letters out of the box, also those not drawn yet: a Backspace in an empty box does nothing. Null when the box is empty.
    private static async ValueTask<CardReplySend?> Erase(PromptTerminal terminal, string typed, int letters)
    {
        for (var look = 0; look < Looks; look++)
        {
            // anything else is somebody typing
            if (typed.Length > letters || typed.Any(static c => c != Insert[0]))
            {
                return CardReplySend.Draft;
            }

            // why: an unread box is looked at again, but gets no more keys
            var presses = look == 0 || typed.Length > 0 ? letters : 0;
            if (!await Backspaces(terminal, presses).ConfigureAwait(false))
            {
                return CardReplySend.Refused;
            }

            var now = await After(terminal).ConfigureAwait(false);
            if (now is { Typed.Length: 0 })
            {
                return null;
            }

            typed = now?.Typed ?? string.Empty;
        }

        return CardReplySend.NoLetters;
    }

    private static async ValueTask<bool> Backspaces(PromptTerminal terminal, int presses)
    {
        for (var press = 0; press < presses; press++)
        {
            if (!await terminal.Press("BSpace").ConfigureAwait(false))
            {
                return false;
            }
        }

        return true;
    }

    private static async ValueTask<PromptScreen?> After(PromptTerminal terminal)
    {
        await terminal.Pause().ConfigureAwait(false);
        return await terminal.Screen().ConfigureAwait(false) is { } styled ? PromptScreen.Read(styled) : null;
    }
}
