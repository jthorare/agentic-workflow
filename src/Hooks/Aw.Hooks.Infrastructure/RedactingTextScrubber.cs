using Aw.Hooks.Core.Ports;
using Aw.Redaction;

namespace Aw.Hooks.Infrastructure;

/// <summary>Scrubs sensitive text via the shared Tier-0 <see cref="Redactor"/>.</summary>
internal sealed class RedactingTextScrubber : ITextScrubber
{
    public string Scrub(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = Redactor.Default.Scrub(text);
        return result.Outcome == ScrubOutcome.Blocked ? "[REDACTED:blocked]" : result.Text;
    }
}
