using Aw.Redaction;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Single-line secret scrubbing shared by spoken intent formatting and widget snapshots via tier-0 <see cref="IRedactor"/>.</summary>
internal static class ScrubbedText
{
    private const string BlockedPlaceholder = "[REDACTED]";

    /// <summary>Scrubs <paramref name="text"/> through <paramref name="redactor"/> and collapses control whitespace to single spaces.</summary>
    internal static string Clean(string? text, IRedactor redactor)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var result = redactor.Scrub(text);
        var safe = result.Outcome == ScrubOutcome.Blocked ? BlockedPlaceholder : result.Text;
        return string.Join(' ', safe.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
    }
}
