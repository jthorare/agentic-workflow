using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words of what runs when a card enters or leaves a column.</summary>
internal static class BoardRules
{
    /// <summary>Every rule that counts, the ones that run skills too.</summary>
    /// <param name="read">What Sindri says.</param>
    /// <returns>The rules.</returns>
    internal static IReadOnlyList<BoardBindingRowView> Of(BoardBindingsListView read) =>
        [.. (read.Bindings ?? []).Concat(read.SkillRules ?? []).Where(static r => !r.Disabled).DistinctBy(static r => r.Id, StringComparer.Ordinal)];

    /// <summary>The workflow or the skills of a rule.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Its words.</returns>
    internal static string Runs(BoardBindingRowView rule) =>
        BoardText.Clean(rule.Workflow) is { Length: > 0 } workflow ? workflow
        : string.Join(" + ", (rule.Skills ?? []).Select(static s => "/" + BoardText.Clean(s.Skill).TrimStart('/')));

    /// <summary>A rule as a column's head says it.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>One line.</returns>
    internal static string Line(BoardBindingRowView rule) => $"{When(rule)}: {Runs(rule)}{(rule.Paused ? " (paused)" : string.Empty)}";

    /// <summary>When a rule runs.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The words.</returns>
    internal static string When(BoardBindingRowView rule) => rule.Event switch
    {
        "enter" => Labels.BoardTriggerEnter,
        "exit" => Labels.BoardTriggerExit,
        _ => BoardText.Clean(rule.ActionName ?? rule.Event),
    };
}
