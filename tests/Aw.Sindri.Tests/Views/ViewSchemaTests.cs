using System.Globalization;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Infrastructure.Views;

namespace Aw.Sindri.Tests.Views;

/// <summary>The views schema version: it moves with every fold or row-shape change, and the projector rebuilds the views from the ledger when it differs.</summary>
public sealed class ViewSchemaTests
{
    [Fact, Trait("Lane", "unit")]
    public void Version_is_65() =>
        Assert.Equal(65, ViewSchema.Version);   // the boards row carries the board's icon (#6105); 64: the needs-you kind gains agent-asks and its subject gains card (#6878); 63: the board-cards row holds where the card stands in its column's skills (#6774); 62: the board-cards row carries the agent chosen for the card (#6916); 61: the binding row carries the skills of a column (#6774); 60: the launch row names the launch a wake continued (#6752); 59: the needs-you kind gains agent-back (#6571); 58: the launch row carries the folder the session opened in, so resume starts there (#6425); the launch row's step carries its for_each item (#6368); the needs-you row's highRisk field (issue 5561); it carries a workflow question's choices, whether it takes text and which question it shows (#5869)

    [Fact, Trait("Lane", "unit")]
    public void The_view_migrations_are_these_and_leave_no_gap()
    {
        // why: every migration by name, no gaps (AW-DATA-005); two that take the same number conflict here
        string[] expected =
        [
            "0001_views",
            "0002_items",
            "0003_requests_decisions_needs_you",
            "0004_jobs",
            "0005_launches",
            "0006_recipe_stats",
            "0007_code_index",
            "0008_model_history",
            "0009_projects",
            "0010_rebuilt_through",
            "0011_todos",
            "0012_workflow_runs",
            "0013_item_links",
            "0014_launch_nodes",
            "0015_launch_idle",
            "0016_items_state",
            "0017_home_rows",
            "0018_boards_worktrees_and_links",
            "0019_board_card_history",
            "0020_board_bindings",
            "0021_inbox_triage",
            "0022_board_card_replies",
        ];
        Assert.Equal(expected, ViewsDatabase.Migrations.Select(static m => string.Create(CultureInfo.InvariantCulture, $"{m.Version:D4}_{m.Name}")), StringComparer.Ordinal);
    }
}
