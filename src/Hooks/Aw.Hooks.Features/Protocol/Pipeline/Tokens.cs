namespace Aw.Hooks.Features.Protocol.Pipeline;

internal static class Tokens
{
    internal static bool OneOf(string? value, params ReadOnlySpan<string> choices)
    {
        foreach (var choice in choices)
        {
            if (string.Equals(value, choice, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool Starts(string[] words, params ReadOnlySpan<string> prefix) =>
        words.AsSpan().StartsWith(prefix, StringComparer.Ordinal);
}
