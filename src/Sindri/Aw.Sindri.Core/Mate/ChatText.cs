using System.Globalization;

namespace Aw.Sindri.Core.Mate;

/// <summary>What a chat may type into an agent's terminal (issue 5668).</summary>
public static class ChatText
{
    /// <summary>The longest message.</summary>
    public const int Max = 4000;

    // why: "/clear" would end the conversation, and "!" runs a shell command. An invisible character before it may get lost on the way
    /// <summary>Whether the text is a command of the agent or of its shell.</summary>
    public static bool IsCommand(string? text)
    {
        var first = (text ?? string.Empty).FirstOrDefault(static c => !char.IsWhiteSpace(c) && !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format);
        return first is '/' or '!';
    }

    /// <summary>What a refusal of <see cref="EndsAgent"/> says.</summary>
    public const string Ending = "exit and quit on their own would end the agent; nothing was typed (fix: say it in a sentence, or use its terminal)";

    // why: Claude Code ends on either word alone
    /// <summary>Whether the text is only the word that ends the agent.</summary>
    public static bool EndsAgent(string? text)
    {
        var word = string.Concat((text ?? string.Empty).Where(static c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format)).Trim();
        return word.Equals("exit", StringComparison.OrdinalIgnoreCase) || word.Equals("quit", StringComparison.OrdinalIgnoreCase);
    }

    // why: only as the first key in an empty box, so a space before it makes it text
    /// <summary>Whether the text is one line a chat may send.</summary>
    public static bool IsOneLine(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= Max && !text.Any(static c => char.IsControl(c) || c is '\u2028' or '\u2029');
}
