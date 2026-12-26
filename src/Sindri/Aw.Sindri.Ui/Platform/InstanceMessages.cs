using System.Diagnostics.CodeAnalysis;

namespace Aw.Sindri.Ui.Platform;

/// <summary>The messages a later launch sends the running instance (<see cref="ISingleInstance.Send"/>).</summary>
public static class InstanceMessages
{
    /// <summary>Bring the window forward; navigate nowhere.</summary>
    public const string Focus = "focus";

    /// <summary>The URI scheme registered for Sindri deep links.</summary>
    public const string Scheme = "sindri://";

    /// <summary>The longest message a running instance reads (a deep link is far shorter); longer ones are dropped.</summary>
    public const int MaxLength = 512;

    /// <summary>Strips a leading <see cref="Scheme"/> (case-insensitive) and trailing slashes from a deep-link argument.</summary>
    /// <param name="text">A deep link with or without the 'sindri://' prefix.</param>
    /// <returns>The normalized deep-link path.</returns>
    public static string StripScheme(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var stripped = text.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase) ? text[Scheme.Length..] : text;
        return stripped.TrimEnd('/');
    }

    /// <summary>Extracts the normalized deep-link path when <paramref name="text"/> starts with <see cref="Scheme"/> (case-insensitive).</summary>
    /// <param name="text">A URI string.</param>
    /// <param name="target">The normalized path without the scheme or trailing slashes (empty for bare 'sindri://').</param>
    /// <returns>True when <paramref name="text"/> uses the 'sindri://' scheme.</returns>
    public static bool TryStripScheme(string? text, [NotNullWhen(true)] out string? target)
    {
        if (text is not null && text.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            target = text[Scheme.Length..].TrimEnd('/');
            return true;
        }

        target = null;
        return false;
    }

    /// <summary>Whether a launch's argument is a deep link worth forwarding: a path with a subject, or a page link with none ('projects', 'setup').</summary>
    /// <param name="text">The argument, without the 'sindri://' scheme.</param>
    /// <returns>True when it is a link.</returns>
    public static bool IsLink(string text) =>
        text.Contains('/', StringComparison.Ordinal) || Navigation.DeepLink.TryParse(text, out _);
}
