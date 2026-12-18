namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>
/// Sanitizes pane header titles, lanes, and badges in the Live Wall (boards spec PR 12)
/// by delegating to <see cref="UntrustedText.Line"/> so ANSI escapes (CSI/OSC/C1),
/// Unicode bidi overrides/isolates, and control characters are stripped consistently across the UI.
/// </summary>
internal static class WallSanitizer
{
    /// <summary>Returns a clean single-line header string with ANSI escapes and bidi controls removed.</summary>
    internal static string Clean(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : UntrustedText.Line(text).Trim();
}
