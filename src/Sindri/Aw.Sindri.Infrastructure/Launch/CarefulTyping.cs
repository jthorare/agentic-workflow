namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The careful way of typing, for the chat with any other session (issue 7040): an ordinary session asks for permissions often, so nothing is typed into a screen without a
/// readable input box, and Enter goes only into a box that shows the line.
/// </summary>
/// <param name="codex">Whether the agent is Codex.</param>
internal sealed class CarefulTyping(bool codex)
{
    private string? _before;

    /// <summary>True: no input box could be read, so nothing was typed.</summary>
    public bool Unreadable { get; private set; }

    /// <summary>True: Codex's box held a draft before the first key. Claude Code's draft is found by <see cref="AgentPrompt"/>.</summary>
    public bool Draft { get; private set; }

    /// <summary>Looks at the screen before the first key, and keeps it.</summary>
    /// <param name="styled">The screen with its styles, or null when it can't be read.</param>
    /// <returns>True when nothing may be typed. A list to pick from is left to the question check, which says so.</returns>
    internal bool Refuses(string? styled)
    {
        _before = Plain(styled);
        Unreadable = _before is null || (AgentInputBox.Shows(_before, before: null, "x", codex) is null && !AgentInputBox.AsksToPick(_before));
        Draft = _before is not null && AgentInputBox.HoldsCodexDraft(_before, PromptScreen.Undimmed(styled!));   // why: _before is null when styled is
        return Unreadable;
    }

    /// <summary>Whether the box surely shows the line.</summary>
    /// <param name="styled">The screen with its styles, or null when it can't be read.</param>
    /// <param name="line">The text that was typed.</param>
    /// <returns>False in every doubt.</returns>
    internal bool Shows(string? styled, string line) => Plain(styled) is { } screen && AgentInputBox.Shows(screen, _before, line, codex) == true;

    private static string? Plain(string? styled) => styled is null ? null : PromptScreen.Read(styled).Text;
}
