using System.Globalization;

namespace Aw.Sindri.Features.Chat;

/// <summary>What a chat may type into an agent's terminal (issue 5668).</summary>
internal static class ChatText
{
    internal const int Max = 4000;

    // why: "/clear" would end the conversation, and "!" runs a shell command. An invisible character before it may get lost on the way
    internal static bool IsCommand(string? text)
    {
        var first = (text ?? string.Empty).FirstOrDefault(static c => !char.IsWhiteSpace(c) && !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format);
        return first is '/' or '!';
    }

    // why: only as the first key in an empty box, so a space before it makes it text
    internal static bool OpensHelp(string provider, string text) => text.StartsWith('?') && string.Equals(provider, "claude-code", StringComparison.Ordinal);

    internal static bool IsOneLine(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= Max && !text.Any(static c => char.IsControl(c) || c is '\u2028' or '\u2029');
}
