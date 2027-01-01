namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>
/// The words the app matches on, in one place, each with the field it is compared with. Against a subject's kind: <see cref="Decision"/>
/// (the one test for a decision row, read through <see cref="NeedsYouEntry.DecisionId"/>) and <see cref="Service"/>
/// (which details a row shows). Against a row's own kind: <see cref="Decision"/> and <see cref="Failure"/> only pick the fallback chip, <see cref="Note"/> its action's label, and <see cref="Question"/> where its click goes. The queue groups are Home's counts.
/// </summary>
internal static class NeedsYouKinds
{
    /// <summary>A decision: a subject's kind (the decision-row test) and a row's kind (its fallback chip).</summary>
    internal const string Decision = "decision";

    /// <summary>A service (a failure row): a subject's kind.</summary>
    internal const string Service = "service";

    /// <summary>A failure: a row's kind.</summary>
    internal const string Failure = "failure";

    /// <summary>A lost agent that reports again: a row's kind (its fallback chip).</summary>
    internal const string AgentBack = "agent-back";

    /// <summary>A workflow's note: a row's kind. Its MarkWorkflowRunSeen action reads "Dismiss" (issue 5368).</summary>
    internal const string Note = "workflow-notify";

    /// <summary>A failed workflow run: a row's kind. The app heads these by workflow.</summary>
    internal const string RunFailed = "run-failed";

    /// <summary>A workflow's question: a row's kind. A click opens the row itself, never its served route (issue 5368).</summary>
    internal const string Question = "question";

    /// <summary>A card's agent that waits for an answer: a row's kind. Its chip says ASKS.</summary>
    internal const string AgentAsks = "agent-asks";

    /// <summary>A card that Auto-move stopped after its last allowed round: a row's kind. Its chip says STOPPED.</summary>
    internal const string CardStopped = "card-stopped";

    /// <summary>The kinds of row a server from before the recipe engine went still sends (a desk task, a parked run, a skill wait, a changed recipe): the app does not show them.</summary>
    internal static readonly string[] Retired = ["desk", "park", "skillWaiting", "recipe"];

    /// <summary>The id of the setup row a server from before PR4b still sends for the recipes (action ApproveAllRecipes): the recipe pages are gone, so the app does not show it. Other setup rows stay.</summary>
    internal const string RetiredRecipesRowId = "setup:recipes";

    /// <summary>The queue's running group.</summary>
    internal const string Running = "running";

    /// <summary>The queue's with-you group.</summary>
    internal const string WithYou = "withYou";

    /// <summary>The queue's queued group.</summary>
    internal const string Queued = "queued";
}
