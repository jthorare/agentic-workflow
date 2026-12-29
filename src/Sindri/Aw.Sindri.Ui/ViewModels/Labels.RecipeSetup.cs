namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): an agent sets up how an app starts (issue 6114).</summary>
internal static partial class Labels
{
    /// <summary>The button of a repo without a workshop file.</summary>
    public const string RecipeAsk = "Set it up with an agent";

    public const string RecipeFix = "Ask the agent to fix it";

    public const string RecipeOpenCard = "Open that card";

    internal const string RecipeAskedTitle = "An agent is writing the start steps";

    internal const string RecipeAskedText = "It works on the card. When it is done, open that card and press Try it. You read the steps before anything starts.";

    internal const string RecipeNoBoard = "No board has this repo. Make one on Work first.";

    internal const string RecipeFixAsked = "The agent got the output. Press Start again when it says it is done.";

    internal static string RecipeCardTitle(string repo) => $"Set up how {repo} starts";

    internal static IReadOnlyList<string> RecipeSteps { get; } = ["1 Ask an agent", "2 The agent writes it", "3 You read and approve", "4 Sindri starts it"];
}
