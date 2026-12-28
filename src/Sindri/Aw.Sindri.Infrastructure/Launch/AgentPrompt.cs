using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Gets an agent's prompt ready for a line, and checks that the line arrived before Enter is pressed (issue 7089). Claude Code can use vim keys: in normal and visual mode a letter is a
/// command, so a typed line vanishes. Its screen names insert and visual mode only.
/// </summary>
internal static class AgentPrompt
{
    // the second press is for a hidden mode name: the first one leaves normal mode and shows nothing
    private const int Probes = 2;
    private const int Looks = 4;
    private const string Insert = "i";

    /// <summary>Looks at the screen and leaves the prompt taking letters. A draft is never touched.</summary>
    /// <param name="terminal">The agent's terminal.</param>
    /// <param name="styled">Its screen now, with the styles, or null when it can't be read.</param>
    /// <returns>Why no line may be typed, or null. A screen with no Claude Code prompt on it stops nothing.</returns>
    internal static async ValueTask<CardReplySend?> Hindrance(PromptTerminal terminal, string? styled)
    {
        if (styled is null)
        {
            return null;
        }

        var screen = PromptScreen.Read(styled);
        if (AgentInputBox.AsksToPick(screen.Text))
        {
            return CardReplySend.Asking;
        }

        if (screen.Typed is not { } draft)
        {
            return null;
        }

        if (draft.Length > 0)
        {
            return CardReplySend.Draft;
        }

        return await TakesLetters(terminal, screen.Mode).ConfigureAwait(false) ? null : CardReplySend.NoLetters;
    }

    /// <summary>Waits until the input box shows the line.</summary>
    /// <param name="terminal">The agent's terminal.</param>
    /// <param name="line">The line that was typed.</param>
    /// <returns>True when it shows, false when the box stays without it, null when no box can be read.</returns>
    internal static async ValueTask<bool?> Shows(PromptTerminal terminal, string line)
    {
        bool? shows = false;
        for (var look = 0; look < Looks && shows == false; look++)
        {
            await terminal.Pause().ConfigureAwait(false);
            shows = Look(await terminal.Screen().ConfigureAwait(false), line, terminal.Careful);
        }

        return shows;
    }

    private static bool? Look(string? styled, string line, CarefulTyping? careful)
    {
        if (careful is not null)
        {
            return careful.Shows(styled, line);
        }

        return styled is null ? null : AgentInputBox.Holds(PromptScreen.Read(styled).Text, line);
    }

    private static async ValueTask<bool> TakesLetters(PromptTerminal terminal, PromptMode mode)
    {
        if (mode == PromptMode.Insert)
        {
            return true;
        }

        // why: Escape leaves visual mode, and it stops an agent that works, so it is pressed for a named visual mode and an ended turn only
        if (mode == PromptMode.Visual && !await LeavesVisual(terminal).ConfigureAwait(false))
        {
            return false;
        }

        bool? takes = null;
        for (var probe = 0; probe < Probes && takes is null; probe++)
        {
            takes = await Probe(terminal).ConfigureAwait(false);
        }

        return takes == true;
    }

    private static async ValueTask<bool> LeavesVisual(PromptTerminal terminal) =>
        terminal.Idle() && await terminal.Press("Escape").ConfigureAwait(false) && await After(terminal).ConfigureAwait(false) is { Typed.Length: 0, Mode: not PromptMode.Visual };

    // why: normal mode shows nothing on the screen, and neither does a prompt without vim keys; an i tells them apart, and the box is empty here
    // Types an i. True: letters are text now, and the box is empty. False: give up. Null: nothing to see yet.
    private static async ValueTask<bool?> Probe(PromptTerminal terminal)
    {
        if (!await terminal.Type(Insert).ConfigureAwait(false) || await After(terminal).ConfigureAwait(false) is not { Typed: { } typed } now)
        {
            return false;
        }

        if (typed.Length == 0)
        {
            return now.Mode == PromptMode.Insert ? true : null;
        }

        // the i is text here, so it is taken out again; anything else is somebody typing
        return string.Equals(typed, Insert, StringComparison.Ordinal) && await terminal.Press("BSpace").ConfigureAwait(false) && await After(terminal).ConfigureAwait(false) is { Typed.Length: 0 };
    }

    private static async ValueTask<PromptScreen?> After(PromptTerminal terminal)
    {
        await terminal.Pause().ConfigureAwait(false);
        return await terminal.Screen().ConfigureAwait(false) is { } styled ? PromptScreen.Read(styled) : null;
    }
}
