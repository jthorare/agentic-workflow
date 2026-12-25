namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the decision in a card's panel (issue 5251).</summary>
internal static partial class Labels
{
    /// <summary>A press that needs words while the box is empty.</summary>
    internal const string CardDecisionNeedsText = "Write your words first.";

    /// <summary>"Suggested: yes. " and the tradeoff, when one came.</summary>
    internal static string CardDecisionSuggestion(string option, string tradeoff) => "Suggested: " + option + (tradeoff.Length > 0 ? ". " + tradeoff : string.Empty);

    /// <summary>The effect, then what it goes to.</summary>
    internal static string CardDecisionPending(string effect, string target) => effect + "\nTarget: " + target;

    /// <summary>One button's words.</summary>
    internal static string CardDecisionMove(string action, string? option) => action switch
    {
        "accept" => "Accept the suggestion: " + option,
        "choose" => option ?? "Send my answer",
        "clarify" => "Ask for clarification",
        "defer" => "Later (tomorrow)",
        _ => action,
    };
}
