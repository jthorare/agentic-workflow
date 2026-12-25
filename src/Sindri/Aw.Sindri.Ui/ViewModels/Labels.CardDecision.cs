using System.Globalization;
using Aw.Kernel;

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

    /// <summary>Said under a pick that sends no words while some are typed.</summary>
    internal const string CardDecisionTextStays = "Your words are not sent with this button.";

    /// <summary>A press that got no answer back.</summary>
    internal static string CardDecisionUnsure(Error error) => "Sindri didn't answer, so your answer may have been sent; check the decision before you press again. " + InstanceRefused(error);

    /// <summary>The card's decision couldn't be read.</summary>
    internal static string CardDecisionUnread(Error error) => "Couldn't read the card's decision. " + InstanceRefused(error);

    /// <summary>"2 more decisions wait on this card."</summary>
    internal static string CardDecisionMore(int more) => more == 1
        ? "1 more decision waits on this card."
        : string.Create(CultureInfo.InvariantCulture, $"{more} more decisions wait on this card.");

    /// <summary>One button's words.</summary>
    internal static string CardDecisionMove(string action, string? option) => action switch
    {
        "accept" => "Accept the suggestion: " + option,
        "choose" => option ?? "Send my answer",
        "clarify" => "Ask for clarification",
        "defer" => "Later (tomorrow)",
        _ => action,
    };

    /// <summary>What was asked about a decision before.</summary>
    /// <param name="by">Who asked.</param>
    /// <param name="at">When, in the reader's zone.</param>
    /// <param name="text">What was asked.</param>
    /// <returns>The words.</returns>
    internal static string CardDecisionAsked(string by, DateTimeOffset at, string text) =>
        string.Create(CultureInfo.InvariantCulture, $"You asked ({by}, {at:d MMM HH:mm}): {text}");

    /// <summary>What became of a send for another decision than the one shown.</summary>
    /// <param name="question">That decision's question.</param>
    /// <param name="words">What became of it.</param>
    /// <returns>The words.</returns>
    internal static string CardDecisionAbout(string question, string words) => "About \u201c" + question + "\u201d: " + words;
}
