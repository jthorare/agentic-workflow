using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>
/// The app's own copy (<see cref="Labels"/>, continued): an agent sets up how an app starts (issue 6114).
/// Ported from Clawban, blood/screens/work/trial.blood and blood/screens/workshop/setup.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
internal static partial class Labels
{
    /// <summary>The button of a repo without a workshop file.</summary>
    public const string RecipeAsk = "Set it up with an agent";

    public const string RecipeOpenCard = "Open that card";

    public const string RecipeOpenWork = "Open Work";

    public const string RecipeFix = "Ask the agent to fix it";

    public const string RecipeFixSend = "Send to the agent";

    public const string RecipeFixCancel = "Don't send";

    public const string RecipeFixRead = "The agent gets exactly this:";

    internal const string RecipeAskedTitle = "An agent is setting this up";

    internal const string RecipeAskedText = "Open its card to see how far it is. When it is done, press Try it on that card.";

    internal const string RecipeNoBoard = "No board has this repo. Make one on Work first.";

    internal const string RecipeTooMany = "This repo had too many setup cards. Write .agentic-workflow/workshop.json by hand.";

    internal static string RecipeWorks(string repo) => $"It works. Merge this card's pull request, and every new card of {repo} can use it.";

    internal static string RecipeAsked(string outcome) => outcome switch
    {
        "started" or "resumed" or "answered" or "delivered" => RecipeAskedText,
        "queued" => "Its card waits for a free agent. " + RecipeAskedText,
        _ => "Sindri can't tell if the agent started. Open its card and look.",
    };

    internal static string RecipeNotStarted(Error error) =>
        IsStartUnanswered(error)
            ? "No answer came from Sindri, so the agent may have started. Press Set it up with an agent: it asks with the same request."
            : "The setup card is on the board, but no agent started on it. " + CardStartFailed(error, resumes: false);

    internal static string RecipeFixAsked(string outcome, string again) => outcome switch
    {
        "started" or "resumed" or "answered" or "delivered" => $"The agent has the output. When it says it is done, press {again}. Changed steps are shown before they start.",
        "queued" => $"The agent gets the output when its turn ends. Press {again} when it says it is done.",
        _ => "Sindri can't tell if the agent got the output. Open the card and look.",
    };

    internal static string RecipeFixNotSent(Error error) =>
        IsStartUnanswered(error)
            ? "No answer came from Sindri, so the agent may have the output. Press Send to the agent: it asks with the same request."
            : CardStartFailed(error, resumes: false);

    internal static string RecipeCardTitle(string repo) => $"Set up how {repo} starts";

    internal static IReadOnlyList<string> RecipeSteps { get; } = ["1 Ask an agent", "2 It writes the steps", "3 You check and approve them", "4 Sindri starts the app"];
}
