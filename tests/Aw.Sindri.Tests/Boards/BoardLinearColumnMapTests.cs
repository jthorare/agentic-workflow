using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Pure unit tests for <see cref="BoardLinearColumnMap"/> and <see cref="DefaultBoard.TryLinearProjectKey"/> (issue 5524).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardLinearColumnMapTests
{
    private static readonly IReadOnlyList<string> _withBacklog = ["Backlog", "To Do", "In Progress", "In Review", "Done"];
    private static readonly IReadOnlyList<string> _withoutBacklog = ["To Do", "In Progress", "Drafts", "In Review", "Done"];
    private static readonly IReadOnlyList<string> _custom = ["Intake", "Working", "Shipped"];

    [Theory]
    [InlineData("triage", "Backlog")]
    [InlineData("backlog", "Backlog")]
    [InlineData("unstarted", "Backlog")]
    [InlineData("started", "In Progress")]
    public void Maps_linear_state_types_to_matching_columns(string stateType, string expected) =>
        Assert.Equal(expected, BoardLinearColumnMap.Map(stateType, _withBacklog, alreadyOnBoard: false));

    [Theory]
    [InlineData("triage", "Backlog")]
    [InlineData("backlog", "Backlog")]
    [InlineData("unstarted", "Backlog")]
    [InlineData("started", "In Progress")]
    public void Maps_backlog_triage_and_unstarted_to_backlog_on_default_columns(string stateType, string expected) =>
        Assert.Equal(expected, BoardLinearColumnMap.Map(stateType, DefaultBoard.Columns, alreadyOnBoard: false));

    [Theory]
    [InlineData("triage", "To Do")]
    [InlineData("backlog", "To Do")]
    [InlineData("unstarted", "To Do")]
    [InlineData("started", "In Progress")]
    public void Falls_back_to_to_do_on_older_boards_without_backlog(string stateType, string expected) =>
        Assert.Equal(expected, BoardLinearColumnMap.Map(stateType, _withoutBacklog, alreadyOnBoard: false));

    [Fact]
    public void Canceled_and_completed_are_skipped_when_not_on_board_and_map_to_done_when_already_on_board()
    {
        Assert.Null(BoardLinearColumnMap.Map("canceled", _withBacklog, alreadyOnBoard: false));
        Assert.Null(BoardLinearColumnMap.Map("completed", _withBacklog, alreadyOnBoard: false));
        Assert.Null(BoardLinearColumnMap.Map("duplicate", _withBacklog, alreadyOnBoard: false));
        Assert.Equal("Done", BoardLinearColumnMap.Map("canceled", _withBacklog, alreadyOnBoard: true));
        Assert.Equal("Done", BoardLinearColumnMap.Map("completed", _withBacklog, alreadyOnBoard: true));
        Assert.Equal("Shipped", BoardLinearColumnMap.Map("canceled", _custom, alreadyOnBoard: true));
        Assert.Equal("Shipped", BoardLinearColumnMap.Map("completed", _custom, alreadyOnBoard: true));
    }

    [Fact]
    public void Custom_column_names_fall_back_to_first_and_last_columns()
    {
        Assert.Equal("Intake", BoardLinearColumnMap.Map("unstarted", _custom, alreadyOnBoard: false));
        Assert.Equal("Intake", BoardLinearColumnMap.Map("started", _custom, alreadyOnBoard: false));
        Assert.Equal("Shipped", BoardLinearColumnMap.Map("completed", _custom, alreadyOnBoard: true));
        Assert.Null(BoardLinearColumnMap.Map("started", [], alreadyOnBoard: false));
    }

    [Theory]
    [InlineData("linear:project/00000000-0000-4000-8000-000000000001", true, "00000000-0000-4000-8000-000000000001")]
    [InlineData("linear:project/fx-checkout", true, "fx-checkout")]
    [InlineData("linear:project/", false, "")]
    [InlineData("linear:issue/abc", false, "")]
    [InlineData("linear:project/bad space", false, "")]
    [InlineData(null, false, "")]
    public void TryLinearProjectKey_validates_format(string? input, bool expectedValid, string expectedSuffix)
    {
        var ok = DefaultBoard.TryLinearProjectKey(input, out var suffix);

        Assert.Equal(expectedValid, ok);
        Assert.Equal(expectedSuffix, suffix);
    }
}
