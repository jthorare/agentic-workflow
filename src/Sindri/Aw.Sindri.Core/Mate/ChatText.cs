using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ids;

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

    // why: only as the first key in an empty box, so a space before it makes it text
    /// <summary>Whether the text would open Claude Code's help.</summary>
    public static bool OpensHelp(AgentId provider, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.StartsWith('?') && string.Equals(provider.Value, "claude-code", StringComparison.Ordinal);
    }

    /// <summary>Whether the text is one line a chat may send.</summary>
    public static bool IsOneLine(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= Max && !text.Any(static c => char.IsControl(c) || c is '\u2028' or '\u2029');
}
