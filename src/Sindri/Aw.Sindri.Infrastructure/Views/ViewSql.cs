using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Infrastructure.Views;

/// <summary>views.db's SQL. A view's table comes from this fixed map (<see cref="ViewNames"/>), never from input.</summary>
internal static class ViewSql
{
    /// <summary>The migration runner's own table (the same runner as the ledger's).</summary>
    internal const string VersionTable = "schema_version";
    /// <summary>1 when at least $count migrations are recorded: the file is fully migrated for this build.</summary>
    internal const string AllApplied = "SELECT (SELECT COUNT(*) FROM schema_version) >= $count";
    /// <summary>How many migrations are recorded (the doctor's older-store row).</summary>
    internal const string CountApplied = "SELECT COUNT(*) FROM schema_version";
    /// <summary>Whether a table exists: views.db is created before its migration commits, so a reader can open it with no tables yet.</summary>
    internal const string TableExists = "SELECT EXISTS (SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name)";

    internal const string StateTable = "projector_state";

    internal const string SelectState =
        "SELECT cursor, schema_version, projected_at, rebuilding, stalled_at, stalled_type, rebuilt_through FROM projector_state WHERE id = 1";

    internal const string InsertState =
        "INSERT INTO projector_state (id, cursor, schema_version, rebuilding) VALUES (1, 0, $schemaVersion, 0) ON CONFLICT (id) DO NOTHING";

    internal const string UpdateState =
        "UPDATE projector_state SET cursor = $cursor, projected_at = $projectedAt, stalled_at = $stalledAt, stalled_type = $stalledType WHERE id = 1";

    internal const string ResetState =
        "UPDATE projector_state SET cursor = 0, schema_version = $schemaVersion, projected_at = $at, rebuilding = 1, stalled_at = NULL, " +
        "stalled_type = NULL, rebuilt_through = $rebuiltThrough WHERE id = 1";


    internal const string FinishRebuild = "UPDATE projector_state SET rebuilding = 0 WHERE id = 1";

    private static readonly Dictionary<string, ViewTable> _tables = new(StringComparer.Ordinal)
    {
        [ViewNames.Services] = new ViewTable("view_services"),
        [ViewNames.Profile] = new ViewTable("view_profile"),
        [ViewNames.Items] = new ViewTable("view_items", Columns(ViewNames.Items)),
        [ViewNames.ItemAliases] = new ViewTable("view_item_aliases"),
        [ViewNames.ItemTimeline] = new ViewTable("view_item_timeline"),
        [ViewNames.Requests] = new ViewTable("view_requests", Columns(ViewNames.Requests)),
        [ViewNames.Decisions] = new ViewTable("view_decisions", Columns(ViewNames.Decisions)),
        [ViewNames.NeedsYou] = new ViewTable("view_needs_you", Columns(ViewNames.NeedsYou)),
        [ViewNames.Jobs] = new ViewTable("view_jobs", Columns(ViewNames.Jobs)),
        [ViewNames.CodeIndex] = new ViewTable("view_code_index"),
        [ViewNames.Launches] = new ViewTable("view_launches", Columns(ViewNames.Launches)),
        [ViewNames.ModelHistory] = new ViewTable("view_model_history"),
        [ViewNames.ModelRuns] = new ViewTable("view_model_runs"),
        [ViewNames.ProjectAttached] = new ViewTable("view_project_attached"),
        [ViewNames.ProjectHidden] = new ViewTable("view_project_hidden"),
        [ViewNames.ItemLinks] = new ViewTable("view_item_links"),
        [ViewNames.WorkflowRuns] = new ViewTable("view_workflow_runs"),
        [ViewNames.Todo] = new ViewTable("view_todo"),
        [ViewNames.HomeRows] = new ViewTable("view_home_rows", Columns(ViewNames.HomeRows)),
        [ViewNames.HomeLinks] = new ViewTable("view_home_links", Columns(ViewNames.HomeLinks)),
        [ViewNames.Boards] = new ViewTable("view_boards"),
        [ViewNames.BoardCards] = new ViewTable("view_board_cards", Columns(ViewNames.BoardCards)),
        [ViewNames.SessionLinks] = new ViewTable("view_session_links", Columns(ViewNames.SessionLinks)),
        [ViewNames.Worktrees] = new ViewTable("view_worktrees", Columns(ViewNames.Worktrees)),
        [ViewNames.BoardCardReplies] = new ViewTable("view_board_card_replies", Columns(ViewNames.BoardCardReplies)),
        [ViewNames.BoardCardHistory] = new ViewTable("view_board_card_history", Columns(ViewNames.BoardCardHistory)),
        [ViewNames.BoardBindings] = new ViewTable("view_board_bindings", Columns(ViewNames.BoardBindings)),
        [ViewNames.InboxTriage] = new ViewTable("view_inbox_triage", Columns(ViewNames.InboxTriage)),
    };

    /// <summary>The columns migrations 0003, 0004 and 0005 generate for <paramref name="view"/>: the ones <see cref="ViewColumns"/> maps, named after the column.</summary>
    private static Dictionary<ViewColumn, string> Columns(string view) =>
        Enum.GetValues<ViewColumn>().Where(column => ViewColumns.JsonPath(view, column) is not null)
            .ToDictionary(static column => column, static column => column.ToString().ToLowerInvariant());

    /// <summary>The table behind <paramref name="view"/>, or null when it isn't a view.</summary>
    /// <param name="view">A <see cref="ViewNames"/> name.</param>
    /// <returns>The table.</returns>
    internal static ViewTable? Table(string view) => _tables.GetValueOrDefault(view);
}
