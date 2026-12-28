using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Why a card's run stopped and what to do next, in words: the engine's own failure kinds and Sindri's diagnostics, with secret shapes masked.</summary>
/// <param name="Reason">The whole reason on one line.</param>
/// <param name="NextStep">What the owner does about it.</param>
internal sealed record BoardStopReason(string Reason, string NextStep)
{
    private const int CardLength = 160;
    private const string NodeHead = "node '";
    private const string Separator = ": ";
    private const string Unavailable = "Reason unavailable";
    private const string Exited = "exit: the agent exited";
    private const string Limited = "limit: the sandbox killed";
    private const string Masked = "[redacted]";
    private const string CodeThrew = "SND-CODE-004: InvalidOperationException: ";
    private const string Inspect = "Open run in card details and inspect the failed step.";
    private const string Retry = "Open run in card details, check what the step left, then run it again.";
    private const string Carry = "Press Continue in card details to pick up on its saved branch, or open run to see what it left.";
    private const string SavedQuestion = "Answer the saved question: ";
    private const string KeptCommits = "; any commits stay on local branch ";   // the engine ends the failure of a skill that pushes with it
    private const string Restart = "Open run in card details, fix the cause, then run it again from the start.";
    private const string Fix = "Open run in card details, fix the cause, then run the step again.";
    private const string Raise = "Open run in card details, raise the limit or make the step smaller, then run it again.";

    /// <summary>The reason cut to what a narrow card holds.</summary>
    public string Short => Reason.Length > CardLength ? Reason[..(CardLength - 1)] + "…" : Reason;

    /// <summary>A failed run's reason, read from the run error as the engine wrote it.</summary>
    /// <param name="error">The run's error, or null.</param>
    /// <returns>The reason and next step.</returns>
    public static BoardStopReason Failed(string? error)
    {
        var text = WithoutNode(FirstLine(error));
        text = text.StartsWith("launch: ", StringComparison.Ordinal) ? text["launch: ".Length..] : text;

        // why: the engine appends recovery detail after "; ", which the panel shows with the whole error
        if (text.StartsWith(Exited, StringComparison.Ordinal))
        {
            return new(Sentence(text["exit: ".Length..].Split(';', 2)[0]), Retry);
        }

        if (text.StartsWith(Limited, StringComparison.Ordinal))
        {
            return new(Sentence(text["limit: ".Length..]), Raise);
        }

        return Diagnosed(text.StartsWith("exit: ", StringComparison.Ordinal) ? text["exit: ".Length..] : text, error);
    }

    // the engine's failure kinds after the launch and exit heads are off
    private static BoardStopReason Diagnosed(string text, string? error)
    {
        if (text.StartsWith("lost", StringComparison.Ordinal))
        {
            return CutOff("The agent session stopped reporting before it finished.", error);
        }

        if (text.StartsWith("interrupted:", StringComparison.Ordinal))
        {
            return CutOff("Sindri stopped while the step was working.", error);
        }

        if (text.StartsWith("stopped:", StringComparison.Ordinal))
        {
            return CutOff("You stopped the agent before the step was done.", error);
        }

        if (text.StartsWith("idle:", StringComparison.Ordinal))
        {
            return new("The agent sat at its prompt without a finished result.", Retry);
        }

        if (text.StartsWith("timeout:", StringComparison.Ordinal))
        {
            return new("The step ran past its time limit.", Retry);
        }

        // why: the session is closed by now, so the answer goes in before the step is run again
        if (text.StartsWith("waiting: ", StringComparison.Ordinal))
        {
            return new($"Waiting on you: {text["waiting: ".Length..]}", "Open run in card details, answer what it asks, then run the step again.");
        }

        if (!text.StartsWith("SND-", StringComparison.Ordinal))
        {
            return new(Unavailable, Inspect);
        }

        // why: a code step's InvalidOperationException is the sentence its author wrote; the type name says nothing to the owner
        return new(text.Replace(CodeThrew, "SND-CODE-004: ", StringComparison.Ordinal), text.StartsWith("SND-CODE-", StringComparison.Ordinal) ? Restart : Fix);
    }

    // A session that ended from outside: what it was waiting on, when the engine saved its question. The question can span lines, so it is read from the whole error.
    private static BoardStopReason CutOff(string what, string? error)
    {
        var whole = Redact(error);
        var kept = whole.LastIndexOf(KeptCommits, StringComparison.Ordinal);
        whole = kept < 0 ? whole : whole[..kept];
        var at = whole.IndexOf(SavedQuestion, StringComparison.Ordinal);
        return new(
            at < 0 ? what : $"{what} It was waiting on: {whole[(at + SavedQuestion.Length)..]}",
            BoardFailedStep.Of(error, stoppedAt: null).CanContinue ? Carry : Retry);
    }

    /// <summary>A served error as it may be drawn: cleaned, on one line, with secret shapes masked.</summary>
    /// <param name="raw">The error as served, or null.</param>
    /// <returns>The whole text, or empty.</returns>
    public static string Redact(string? raw) => SecretShape.Replace(BoardText.Clean(raw), "${keep}" + Masked + "${tail}");

    /// <summary>A waiting run's reason: the served (redacted) question when there is one.</summary>
    /// <param name="question">The cleaned question, or empty.</param>
    /// <returns>The reason and next step.</returns>
    public static BoardStopReason Waiting(string question) =>
        question.Length > 0
            ? new($"Waiting on you: {question}", "Open the card and answer in its chat.")
            : new("Waiting on your decision.", "Open the card to answer.");

    private static string FirstLine(string? raw) => Redact(raw?.Split(['\r', '\n'], 2, StringSplitOptions.TrimEntries)[0]);

    private static string Sentence(string text) => text.Length == 0 ? text : $"{char.ToUpperInvariant(text[0])}{text[1..].TrimEnd('.')}.";

    // The engine writes "node '<id>' failed: <rest>" (and "... failed on item 2: <rest>").
    private static string WithoutNode(string error)
    {
        var close = error.StartsWith(NodeHead, StringComparison.Ordinal) ? error.IndexOf('\'', NodeHead.Length) : -1;
        var at = close < 0 ? -1 : error.IndexOf(Separator, close, StringComparison.Ordinal);
        return at < 0 ? error : error[(at + Separator.Length)..];
    }

    // why: shapes of a secret value, not the words for one: "used its whole token budget" is a diagnostic; the UI references no redaction package.
    // NonBacktracking with no clock (#5671): it takes no lookarounds. The "@" after a URL's credentials is captured and put back, and a
    // "key: value" (eight or more characters, one a digit) has one alternative for each place the first digit can be.
    private static Regex SecretShape { get; } = new(
        @"(?<keep>\bbearer\s+)[A-Za-z0-9._~+/=-]{8,}"
        + @"|(?<keep>(token|secret|password|passwd|api[_-]?key)[""']?\s*=\s*)(""[^""]*""|'[^']*'|[^\s;,]+)"
        + @"|(?<keep>(token|secret|password|passwd|api[_-]?key)[""']?\s*:\s*)[""']?(?:"
        + @"[0-9][^\s""';,]{7,}|[^\s""';,][0-9][^\s""';,]{6,}|[^\s""';,]{2}[0-9][^\s""';,]{5,}|[^\s""';,]{3}[0-9][^\s""';,]{4,}"
        + @"|[^\s""';,]{4}[0-9][^\s""';,]{3,}|[^\s""';,]{5}[0-9][^\s""';,]{2,}|[^\s""';,]{6}[0-9][^\s""';,]+|[^\s""';,]{7,}[0-9][^\s""';,]*)"
        + @"|(?<keep>://)[^/\s:@]+:[^/\s@]+(?<tail>@)"
        + @"|\b(gh[pousr]_[A-Za-z0-9]{10,}|github_pat_\w{20,}|sk-[A-Za-z0-9_-]{16,}|xox[abprs]-[A-Za-z0-9-]{10,}|AKIA[0-9A-Z]{16}|lin_api_\w{10,}|eyJ[\w-]+\.[\w-]+\.[\w-]+)"
        + @"|-----BEGIN [A-Z ]*PRIVATE KEY-----.*",
        RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        Regex.InfiniteMatchTimeout);
}
