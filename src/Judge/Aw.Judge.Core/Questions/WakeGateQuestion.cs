using System.Text.RegularExpressions;
using Aw.Judge.Core.Providers;

namespace Aw.Judge.Core.Questions;

/// <summary>
/// wake-gate: should an agent's message wake its orchestrator now ('send'), wait in the queue ('batch') or be dropped
/// ('drop')? Pure acks, bot chatter and very short text drop, explicit blockers and decision requests send, and an unsure
/// model batches: a missed wake still flushes with the next real send or before the sender idles (outbox-flush.sh).
/// </summary>
public static partial class WakeGateQuestion
{
    /// <summary>The question's name.</summary>
    public const string Name = "wake-gate";

    /// <summary>Deliver now.</summary>
    public const string Send = "send";

    /// <summary>Queue it.</summary>
    public const string Batch = "batch";

    /// <summary>Drop it.</summary>
    public const string Drop = "drop";

    /// <summary>Text this short or shorter (trimmed) carries nothing worth a wake-up.</summary>
    public const int ShortMessageLength = 12;

    /// <summary>The definition.</summary>
    public static QuestionDefinition<WakeGateInput> Definition { get; } = new()
    {
        Name = Name,
        Outputs = [Send, Batch, Drop],
        Criteria = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Send] = "an actionable blocker, a decision request, or a final deliverable that should be delivered immediately",
            [Batch] = "routine progress, status updates and recaps of errors already resolved, to be queued",
            [Drop] = "a pure acknowledgement with no content",
        },
        ContentClass = ContentClass.MessageMeta,
        Threshold = 0.7,
        TimeBudget = TimeSpan.FromSeconds(10),
        Prompt = Prompt,
        PreRules = PreRule,
        FallbackRules = static _ => Batch,
    };

    internal static string? PreRule(WakeGateInput input)
    {
        var trimmed = input.Text.Trim();
        if (AckJson.IsMatch(trimmed))
        {
            return Drop;
        }

        if (BotNoise.IsMatch(trimmed) && !Failure.IsMatch(trimmed))
        {
            return Drop;
        }

        if (Urgent.IsMatch(trimmed))
        {
            return Send;
        }

        return trimmed.Length <= ShortMessageLength ? Drop : null;
    }

    private static string Prompt(WakeGateInput input) =>
        $"An agent wants to send this message to its orchestrator: \"{input.Text}\". "
        + "Classify it as one of: \"send\" (a result, failure, blocker, question, or plan change: deliver it now), "
        + "\"batch\" (progress with nothing to act on: queue it), or \"drop\" (a pure acknowledgement with no content). "
        + "Respond with only the JSON {\"decision\": \"send\"|\"batch\"|\"drop\"}.";

    // A structured ack or idle notice ({"type":"ack"...}).
    [GeneratedRegex(@"^\s*\{\s*""type""\s*:\s*""(ack|idle_notification)""", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AckJson { get; }

    // Chatter bots post into the thread: a planning spinner, a docs or deploy preview notice, a Linear sync note.
    [GeneratedRegex(@"^\s*(?:⏳|⌛)|\b(?:mintlify|vercel|netlify)\b[^\n]{0,80}\b(?:preview|deploy(?:ment)?)\b|^\s*linear:|\bpreview url (?:updated|ready)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BotNoise { get; }

    // A bot notice that reports a failure is still worth a look: it never drops on the bot rule alone.
    [GeneratedRegex(@"\b(?:fail(?:ed|ing|ure)?|error|blocked|blocker|approv(?:e|al)|decision|stuck|cannot|can'?t|broken|red|need(?:s)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Failure { get; }

    // An explicit blocker or decision request. An incidental word ("fixed the error", "0 tests failed", "no blocker") goes to the model.
    [GeneratedRegex(
        @"\b(?:blocked(?: on| by|:|\s+[-—])|blocker:|please approve|need(?:s)? (?:your )?decision|(?:ci|build) is red|(?:tests|ci|build) (?:are|is) failing|i(?:'m| am) blocked|cannot (?:continue|proceed)|needs? (?:your )?approv(?:al|e)|awaiting (?:your )?approval|question (?:for you|about)\b|question:)|(?<!\b(?:0|no|zero) )\b(?:build|tests?|ci|lint|migration|deploy(?:ment)?) (?:has |have )?failed\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex Urgent { get; }
}
