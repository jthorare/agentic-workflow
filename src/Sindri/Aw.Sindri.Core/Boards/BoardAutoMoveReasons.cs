namespace Aw.Sindri.Core.Boards;

/// <summary>The decisions of Auto-move (issue 5567) and what the card says about the ones a person wants to know.</summary>
internal static class BoardAutoMoveReasons
{
    /// <summary>The card was moved.</summary>
    internal const string Moved = "moved";

    /// <summary>The run failed, was cancelled or timed out.</summary>
    internal const string RunNotSucceeded = "run-not-succeeded";

    /// <summary>The board's Auto-move is off.</summary>
    internal const string AutoMoveOff = "auto-move-off";

    /// <summary>The binding was edited, paused, disabled or deleted after it started the run.</summary>
    internal const string BindingChanged = "binding-changed";

    /// <summary>A person moved or reopened the card after the run started, also when they put it back.</summary>
    internal const string MovedByPerson = "moved-by-person";

    /// <summary>Something other than a person moved or reopened the card after the run started.</summary>
    internal const string MovedMeanwhile = "moved-meanwhile";

    /// <summary>The card is hands-off, or was for a while during the run.</summary>
    internal const string HandsOff = "hands-off";

    /// <summary>The card already entered the column on its own since a person last moved it.</summary>
    internal const string ChainStopped = "chain-stopped";

    /// <summary>The card is already in the outcome column.</summary>
    internal const string AlreadyThere = "already-there";

    /// <summary>The card is gone or archived.</summary>
    internal const string CardGone = "card-gone";

    /// <summary>What the card shows for a decision, or null when there is nothing a person waits for (it moved, Auto-move is off, the card is gone or already there).</summary>
    /// <param name="reason">The decision.</param>
    /// <param name="column">The column the card would have moved to, or entered.</param>
    /// <returns>One sentence, or null.</returns>
    internal static string? Text(string reason, string? column) => reason switch
    {
        MovedByPerson => $"Auto-move left this card here: it was moved by hand while its workflow ran{Instead(column)}.",
        MovedMeanwhile => $"Auto-move left this card here: something else moved it while its workflow ran{Instead(column)}.",
        HandsOff => $"Auto-move left this card here: it was hands-off while its workflow ran{Instead(column)}.",
        BindingChanged => "Auto-move left this card here: the column's workflow binding changed while its workflow ran.",
        ChainStopped => $"Auto-move stopped: this card already went through {column} on its own since a person last moved it. Move it by hand to start again.",
        _ => null,
    };

    private static string Instead(string? column) => column is null ? string.Empty : $", so it didn't go to {column}";
}
