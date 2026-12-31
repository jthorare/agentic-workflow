namespace Aw.Context.Core.Trust;

/// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence"/>
public static class UntrustedFence
{
    /// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence.Wrap"/>
    public static string Wrap(string source, string? author, string body) =>
        Aw.Kernel.Text.UntrustedFence.Wrap(source, author, body);

    /// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence.Unwrap"/>
    public static string? Unwrap(string source, string fenced) =>
        Aw.Kernel.Text.UntrustedFence.Unwrap(source, fenced);

    /// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence.Holds"/>
    public static bool Holds(string source, string text) =>
        Aw.Kernel.Text.UntrustedFence.Holds(source, text);

    /// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence.MaxTitle"/>
    public const int MaxTitle = Aw.Kernel.Text.UntrustedFence.MaxTitle;

    /// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence.Cap"/>
    public static string Cap(string text, int max = MaxTitle) =>
        Aw.Kernel.Text.UntrustedFence.Cap(text, max);

    /// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence.CapOnWord"/>
    public static string CapOnWord(string text, int max = MaxTitle) =>
        Aw.Kernel.Text.UntrustedFence.CapOnWord(text, max);

    /// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence.Prefix"/>
    public static string Prefix(string text, int length) =>
        Aw.Kernel.Text.UntrustedFence.Prefix(text, length);

    /// <inheritdoc cref="Aw.Kernel.Text.UntrustedFence.Escape"/>
    public static string Escape(string text) =>
        Aw.Kernel.Text.UntrustedFence.Escape(text);
}
