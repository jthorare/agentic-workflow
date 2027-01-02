namespace Aw.Context.Core.Trust;

/// <inheritdoc cref="Kernel.Text.UntrustedFence"/>
public static class UntrustedFence
{
    /// <inheritdoc cref="Kernel.Text.UntrustedFence.Wrap"/>
    public static string Wrap(string source, string? author, string body) =>
        Kernel.Text.UntrustedFence.Wrap(source, author, body);

    /// <inheritdoc cref="Kernel.Text.UntrustedFence.Unwrap"/>
    public static string? Unwrap(string source, string fenced) =>
        Kernel.Text.UntrustedFence.Unwrap(source, fenced);

    /// <inheritdoc cref="Kernel.Text.UntrustedFence.Holds"/>
    public static bool Holds(string source, string text) =>
        Kernel.Text.UntrustedFence.Holds(source, text);

    /// <inheritdoc cref="Kernel.Text.UntrustedFence.MaxTitle"/>
    public const int MaxTitle = Kernel.Text.UntrustedFence.MaxTitle;

    /// <inheritdoc cref="Kernel.Text.UntrustedFence.Cap"/>
    public static string Cap(string text, int max = MaxTitle) =>
        Kernel.Text.UntrustedFence.Cap(text, max);

    /// <inheritdoc cref="Kernel.Text.UntrustedFence.CapOnWord"/>
    public static string CapOnWord(string text, int max = MaxTitle) =>
        Kernel.Text.UntrustedFence.CapOnWord(text, max);

    /// <inheritdoc cref="Kernel.Text.UntrustedFence.Prefix"/>
    public static string Prefix(string text, int length) =>
        Kernel.Text.UntrustedFence.Prefix(text, length);

    /// <inheritdoc cref="Kernel.Text.UntrustedFence.Escape"/>
    public static string Escape(string text) =>
        Kernel.Text.UntrustedFence.Escape(text);
}
