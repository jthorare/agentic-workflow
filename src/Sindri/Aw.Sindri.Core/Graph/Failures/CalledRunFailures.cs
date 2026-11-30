namespace Aw.Sindri.Core.Graph.Failures;

/// <summary>
/// The sentence of a 'run_workflow' step whose called run did not succeed (#4656). Its error is "SND-GRAPH-102: the called run &lt;run id&gt; failed: &lt;that run's error&gt;"
/// (or "... cancelled"): the code is every block's "could not finish", so the §6.1 table has no row for it and the words of the message decide.
/// </summary>
internal static class CalledRunFailures
{
    private const string Code = "SND-GRAPH-102";
    private const string Lead = "the called run ";
    private const string Separator = ": ";
    private const string StepPlaceholder = "{step}";
    private const string Failed = "The run it called failed.";
    private const string Cancelled = "The run it called was cancelled.";
    private const string OpenLabel = "Open that run";

    // why: the called run's steps are another workflow's, so their titles are not known here; a sentence that starts with its step reads right with this in its place
    private const string AnyStep = "A step";

    /// <summary>The failure of a step whose called run failed or was cancelled.</summary>
    /// <param name="step">The step's title.</param>
    /// <param name="code">The code of the step's error.</param>
    /// <param name="message">The error's message, after the code.</param>
    /// <param name="error">The whole error, for Details.</param>
    /// <returns>The failure, or null when the error is not a called run's end (a wait that ran out, a bad slug, another block's failure).</returns>
    internal static StepFailure? Describe(string step, string code, string message, string error)
    {
        if (!string.Equals(code, Code, StringComparison.Ordinal) || Status(message, out var colon) is not { } status)
        {
            return null;
        }

        var cancelled = string.Equals(status, "cancelled", StringComparison.Ordinal);
        if (!cancelled && !string.Equals(status, "failed", StringComparison.Ordinal))
        {
            return null;
        }

        // why: the first words name the status of the run this step called; the reason after them is that run's own (#4672)
        var lead = cancelled ? Cancelled : Failed;
        var reason = colon < 0 ? null : Reason(message[(colon + Separator.Length)..]);
        return new StepFailure(Code, step, reason is null ? lead : lead + " " + reason, OpenLabel, FixCommand: null, SecondaryLabel: null, error) { CalledRun = Called(message) };
    }

    // why: the run id is served as its own field, so the app opens the run and reads no error text (#4672). Status answered, so a space ends the id.
    private static string Called(string message) => message[Lead.Length..message.IndexOf(' ', Lead.Length)];

    // The word after the run id ("failed", "cancelled", or another block's words), and where the called run's own error starts (-1 when there is none).
    private static string? Status(string message, out int colon)
    {
        colon = -1;
        if (!message.StartsWith(Lead, StringComparison.Ordinal))
        {
            return null;
        }

        var space = message.IndexOf(' ', Lead.Length);
        colon = message.IndexOf(Separator, Lead.Length, StringComparison.Ordinal);
        if (space < 0 || (colon >= 0 && colon < space))
        {
            return null;
        }

        return colon < 0 ? message[(space + 1)..] : message[(space + 1)..colon];
    }

    // The called run's error is a run's error ("node '<id>' failed: <code>: <message>"), so the first ": " that starts a code with a sentence wins, as in StepFailures.ForRun.
    private static string? Reason(string inner)
    {
        for (var at = 0; at < inner.Length;)
        {
            var rest = inner[at..];
            if (Nested(rest, out var deeper))
            {
                return deeper;
            }

            if (StepFailures.Describe(AnyStep, rest) is { } known)
            {
                return Own(known);
            }

            var next = inner.IndexOf(Separator, at, StringComparison.Ordinal);
            if (next < 0)
            {
                break;
            }

            at = next + Separator.Length;
        }

        return null;
    }

    // A called run that itself called a run. One that failed too passes that run's reason up, so the chain reads "The run it called failed. <the last run's reason>";
    // one that was cancelled gives no reason: the sentence stays at one level and says only that the called run failed (#4672).
    private static bool Nested(string error, out string? reason)
    {
        reason = null;
        if (!error.StartsWith(Code + Separator, StringComparison.Ordinal) || Status(error[(Code.Length + Separator.Length)..], out var colon) is not { } status)
        {
            return false;
        }

        if (string.Equals(status, "failed", StringComparison.Ordinal) && colon >= 0)
        {
            reason = Reason(error[(Code.Length + Separator.Length + colon + Separator.Length)..]);
        }

        return string.Equals(status, "failed", StringComparison.Ordinal) || string.Equals(status, "cancelled", StringComparison.Ordinal);
    }

    // why: only a sentence that starts with its step ("{step} didn't start: ...") or names none reads right without the called workflow's titles
    private static string? Own(StepFailure known) =>
        FailureSentences.Find(known.Code) is { } row && row.Template.IndexOf(StepPlaceholder, StringComparison.Ordinal) <= 0 ? known.Sentence : null;
}
