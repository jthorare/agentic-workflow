using System.Globalization;
using System.Text;
using Aw.Sindri.Features.GetReviewReadiness;

namespace Aw.Sindri.Host.Text;

/// <summary>The plain text of 'sindri review readiness': the verdict line, one line per hold (code, who acts, what they do, what was seen), then whether this call recorded it.</summary>
internal static class ReadinessText
{
    /// <summary>Renders an answer.</summary>
    /// <param name="link">The link asked about.</param>
    /// <param name="answer">The answer.</param>
    /// <returns>The text, ending in a newline.</returns>
    internal static string Answer(string link, GetReviewReadinessResponse answer)
    {
        var d = answer.Decision;
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{(d.Ready ? "ready" : "held")}: {link} at {d.Head[..Math.Min(12, d.Head.Length)]}, policy revision {d.PolicyRevision}\n");
        foreach (var h in d.Holds)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  {h.Code} ({h.Owner}): {h.NextAction}. Seen: {h.Detail}\n");
        }

        return text.Append(answer.Recorded ? "recorded: new\n" : "recorded: already\n").ToString();
    }
}
