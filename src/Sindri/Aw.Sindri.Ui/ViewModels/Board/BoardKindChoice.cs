using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A kind of board in "+ Add board": its columns, and the skill a card gets when it enters one.</summary>
/// <param name="Label">The name in the list.</param>
/// <param name="Columns">The column names, left to right; empty for the server's default columns.</param>
/// <param name="Skills">The skill of each column that has one.</param>
internal sealed record BoardKindChoice(string Label, IReadOnlyList<string> Columns, IReadOnlyList<(string Column, ColumnSkillView Skill)> Skills)
{
    /// <summary>The default columns; no column runs a skill.</summary>
    internal static BoardKindChoice Standard { get; } = new(Labels.BoardKindStandard, [], []);

    /// <summary>From a bug ticket to a pull request that is ready to merge.</summary>
    internal static BoardKindChoice Bugs { get; } = Line(Labels.BoardKindBugs, "Fix", new ColumnSkillView("bugFixOrchestrator", "ticket"));

    /// <summary>From a spec to a pull request that is ready to merge. The path is the output 'spec' of the card.</summary>
    internal static BoardKindChoice Planned { get; } = Line(Labels.BoardKindPlanned, "Build", new ColumnSkillView("specToProvenPR", "path", "spec"));

    // both kinds differ only in the column that writes the code
    private static BoardKindChoice Line(string label, string work, ColumnSkillView skill) => new(
        label,
        ["Backlog", work, "Review", "Address review", "Ship", "PR champion", "Ready to merge", "Done"],
        [
            (work, skill),
            ("Review", new ColumnSkillView("review", "pull")),
            ("Address review", new ColumnSkillView("addressReview", "pull")),
            ("Ship", new ColumnSkillView("shipRelease", "none", Args: "--no-deploy --no-champion --skip-docs")),
            ("PR champion", new ColumnSkillView("prChampion", "pull")),
        ]);
}
