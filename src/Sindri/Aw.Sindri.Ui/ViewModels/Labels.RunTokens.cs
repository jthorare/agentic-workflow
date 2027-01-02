using System.Globalization;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels;

internal static partial class Labels
{
    /// <summary>A run's tokens against its budget (#3805): "1,200 / 5,000 tokens", "1,200 tokens" with no budget, and nothing for a run that used none and has no budget (or a Sindri that doesn't serve them).</summary>
    /// <param name="tokens">The run's tokens as served, or null.</param>
    /// <returns>The words, or empty.</returns>
    internal static string WfRunTokens(WorkflowRunTokens? tokens) => tokens switch
    {
        null or { Used: <= 0, Budget: null } => string.Empty,
        { Budget: { } budget } capped => string.Create(CultureInfo.InvariantCulture, $"{capped.Used:N0} / {budget:N0} tokens"),
        { } open => string.Create(CultureInfo.InvariantCulture, $"{open.Used:N0} tokens"),
    };

    /// <summary>What the tokens line adds for a run at its budget that did not end on it (#4690). It states where the tokens stand, never why the run ended.</summary>
    internal const string WfRunAtBudgetWords = "at its budget";

    /// <summary>True when the run's tokens are at or over its budget and Sindri does not say the run ended on it (#4690): a parent whose called run failed, say. A run with no kept budget is never at it.</summary>
    /// <param name="tokens">The run's tokens as served, or null.</param>
    /// <returns>True when the line shows in the attention colour.</returns>
    internal static bool WfRunAtBudget(WorkflowRunTokens? tokens) =>
        tokens is { OverBudget: false, Budget: { } budget } && budget > 0 && tokens.Used >= budget;

    /// <summary>The run page's tokens line (#4690): <see cref="WfRunTokens"/>, with ", at its budget" after it for a run at its budget that did not end on it, so the words say what the colour says.</summary>
    /// <param name="tokens">The run's tokens as served, or null.</param>
    /// <returns>The words, or empty.</returns>
    internal static string WfRunTokensLine(WorkflowRunTokens? tokens) =>
        WfRunAtBudget(tokens) ? $"{WfRunTokens(tokens)}, {WfRunAtBudgetWords}" : WfRunTokens(tokens);
}
