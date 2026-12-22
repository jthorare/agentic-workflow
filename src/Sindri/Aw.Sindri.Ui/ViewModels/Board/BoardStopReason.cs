namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Why a card's run stopped and what to do next, in words that are safe to draw: the engine's own failure kinds and Sindri's diagnostics, never raw exception or agent text.</summary>
/// <param name="Reason">The whole reason on one line.</param>
/// <param name="NextStep">What the owner does about it.</param>
internal sealed record BoardStopReason(string Reason, string NextStep)
{
    private const int CardLength = 160;
    private const string NodeHead = "node '";
    private const string Separator = ": ";
    private const string Unavailable = "Reason unavailable";
    private const string CodeThrew = "SND-CODE-004: InvalidOperationException: ";
    private const string Inspect = "Open run in card details and inspect the failed step.";
    private const string Retry = "Open run in card details, check what the step left, then run it again.";
    private const string Fix = "Open run in card details, fix the cause, then run the step again.";

    /// <summary>The reason cut to what a narrow card holds.</summary>
    public string Short => Reason.Length > CardLength ? Reason[..(CardLength - 1)] + "…" : Reason;

    /// <summary>A failed run's reason, read from the run error as the engine wrote it.</summary>
    /// <param name="error">The run's error, or null.</param>
    /// <returns>The reason and next step.</returns>
    public static BoardStopReason Failed(string? error)
    {
        var text = WithoutNode(FirstLine(error));
        foreach (var wrapper in (ReadOnlySpan<string>)["launch: ", "exit: "])
        {
            text = text.StartsWith(wrapper, StringComparison.Ordinal) ? text[wrapper.Length..] : text;
        }

        // why: what follows these engine kinds can carry an exception's own words, so only the kind is read
        if (text.StartsWith("lost", StringComparison.Ordinal))
        {
            return new("The agent session stopped reporting before it finished.", Retry);
        }

        if (text.StartsWith("idle:", StringComparison.Ordinal))
        {
            return new("The agent sat at its prompt without a finished result.", Retry);
        }

        if (text.StartsWith("timeout:", StringComparison.Ordinal))
        {
            return new("The step ran past its time limit.", Retry);
        }

        if (!text.StartsWith("SND-", StringComparison.Ordinal) || LooksSecret(text))
        {
            return new(Unavailable, Inspect);
        }

        // why: a code step's InvalidOperationException is the sentence its author wrote; the type name says nothing to the owner
        return new(text.Replace(CodeThrew, "SND-CODE-004: ", StringComparison.Ordinal), Fix);
    }

    /// <summary>A waiting run's reason: the served (redacted) question when there is one.</summary>
    /// <param name="question">The cleaned question, or empty.</param>
    /// <returns>The reason and next step.</returns>
    public static BoardStopReason Waiting(string question) =>
        question.Length > 0
            ? new($"Waiting on you: {question}", "Open the card and answer in its chat.")
            : new("Waiting on your decision.", "Open the card to answer.");

    private static string FirstLine(string? raw) => BoardText.Clean(raw?.Split(['\r', '\n'], 2, StringSplitOptions.TrimEntries)[0]);

    // The engine writes "node '<id>' failed: <rest>" (and "... failed on item 2: <rest>").
    private static string WithoutNode(string error)
    {
        var close = error.StartsWith(NodeHead, StringComparison.Ordinal) ? error.IndexOf('\'', NodeHead.Length) : -1;
        var at = close < 0 ? -1 : error.IndexOf(Separator, close, StringComparison.Ordinal);
        return at < 0 ? error : error[(at + Separator.Length)..];
    }

    private static bool LooksSecret(string text) =>
        text.Contains("token", StringComparison.OrdinalIgnoreCase)
        || text.Contains("password", StringComparison.OrdinalIgnoreCase)
        || text.Contains("secret", StringComparison.OrdinalIgnoreCase)
        || text.Contains("Bearer ", StringComparison.OrdinalIgnoreCase)
        || text.Contains('=', StringComparison.Ordinal);
}
