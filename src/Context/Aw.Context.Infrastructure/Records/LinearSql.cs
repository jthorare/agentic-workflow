namespace Aw.Context.Infrastructure.Records;

/// <summary>The Linear hub's side-row SQL (migration 0032_s1l_linear_hub). Values are always bound, never formatted in.</summary>
internal static class LinearSql
{
    internal const string StoredStateName = "SELECT state_name FROM linear_issue WHERE key = @key AND state_name IS NOT NULL";

    internal const string StoredIssue =
        "SELECT team_id, identifier, state_id, state_type, assignee_id, priority, estimate, cycle_id, project_id, parent_id, labels, due_date, sort_order, updated_at FROM linear_issue WHERE key = @key";

    /// <summary>The feed's stored cursor; its 's=' part is the watermark of the last finished pass.</summary>
    internal const string StoredCursor = "SELECT coalesce(cursor, '') FROM source_cursor WHERE source = @source AND repo = 'records'";

    internal const string StoredDescription = "SELECT coalesce(description, '') FROM linear_issue WHERE key = @key";

    internal const string StoredComments =
        "SELECT id, author_id, created_at, body, sindri, parent_id FROM linear_comment WHERE issue_key = @key ORDER BY created_at DESC, id ASC";

    internal const string UpsertIssue =
        "INSERT INTO linear_issue (key, team_id, identifier, state_id, state_name, state_type, assignee_id, priority, estimate, cycle_id, project_id, parent_id, labels, due_date, sort_order, updated_at, description) " +
        "VALUES (@key, @team, @identifier, @stateId, @stateName, @stateType, @assignee, @priority, @estimate, @cycle, @project, @parent, @labels, @due, @sortOrder, @updated, @description) " +
        "ON CONFLICT (key) DO UPDATE SET team_id = excluded.team_id, identifier = excluded.identifier, state_id = excluded.state_id, state_name = excluded.state_name, state_type = excluded.state_type, assignee_id = excluded.assignee_id, " +
        "priority = excluded.priority, estimate = excluded.estimate, cycle_id = excluded.cycle_id, project_id = excluded.project_id, parent_id = excluded.parent_id, labels = excluded.labels, " +
        "due_date = excluded.due_date, sort_order = excluded.sort_order, updated_at = excluded.updated_at, description = excluded.description";

    internal const string DeleteComments = "DELETE FROM linear_comment WHERE issue_key = @key";

    internal const string InsertComment =
        "INSERT INTO linear_comment (id, issue_key, author_id, created_at, body, sindri, parent_id) VALUES (@id, @key, @author, @created, @body, @sindri, @parent) " +
        "ON CONFLICT (id) DO UPDATE SET issue_key = excluded.issue_key, author_id = excluded.author_id, created_at = excluded.created_at, body = excluded.body, sindri = excluded.sindri, parent_id = excluded.parent_id";

    internal const string InsertChange = "INSERT INTO linear_issue_change (issue_key, field, \"old\", \"new\", at, via, old_name, new_name) VALUES (@key, @field, @old, @new, @at, @via, @oldName, @newName)";

    internal const string PruneChanges = "DELETE FROM linear_issue_change WHERE at < @cutoff";

    internal const string DeleteChanges = "DELETE FROM linear_issue_change WHERE issue_key = @key";

    internal const string DeleteIssue = "DELETE FROM linear_issue WHERE key = @key";

    private const string VisibleEvenIfRemoved = "r.blocked = 0 AND (r.audience_key IN (SELECT value FROM json_each(@audiences)) OR r.key IN (SELECT value FROM json_each(@records)))";

    private const string Visible = "r.removed_at IS NULL AND " + VisibleEvenIfRemoved;

    private const string IssueColumns =
        "i.key, r.title, r.url, r.state_raw, r.author, r.created_at, r.closed_at, r.audience_key, " +
        "i.team_id, i.identifier, i.state_id, i.state_type, i.assignee_id, i.priority, i.estimate, i.cycle_id, i.project_id, i.parent_id, i.labels, i.due_date, i.sort_order, i.updated_at, i.description";

    // why: one filter for the list and the count, so what a count says is what the list pages through
    private const string IssueFilter =
        "AND (@team IS NULL OR r.audience_key = 'linear:' || @team) AND (@assignee IS NULL OR i.assignee_id = @assignee) " +
        "AND (@states IS NULL OR i.state_type IN (SELECT value FROM json_each(@states))) AND (@project IS NULL OR i.project_id = @project) AND (@cycle IS NULL OR i.cycle_id = @cycle) " +
        "AND (@state IS NULL OR i.state_id = @state) AND (@priority IS NULL OR i.priority = @priority) AND (@label IS NULL OR EXISTS (SELECT 1 FROM json_each(i.labels) WHERE value = @label)) " +
        "AND (@initiative IS NULL OR i.project_id IN (" + InitiativeProjects + ")) ";

    // why: an initiative holds the projects of every initiative below it too. UNION drops an id the walk already has, so initiatives that are each other's parent end it; UNION ALL would run forever
    private const string InitiativeProjects =
        "WITH RECURSIVE below (id) AS (SELECT @initiative UNION SELECT c.id FROM linear_initiative c JOIN below b ON c.parent_id = b.id) " +
        "SELECT p.project_id FROM linear_initiative_project p JOIN below b ON p.initiative_id = b.id";

    /// <summary>Issues newest first by Linear's update time, then key; a page continues after (@afterAt, @afterKey). A filter that is NULL does not narrow.</summary>
    internal const string ListIssues =
        "SELECT " + IssueColumns + " FROM linear_issue i JOIN source_record r ON r.key = i.key WHERE " + Visible + " " + IssueFilter +
        "AND (@afterAt IS NULL OR i.updated_at < @afterAt OR (i.updated_at = @afterAt AND i.key > @afterKey)) " +
        "ORDER BY i.updated_at DESC, i.key ASC LIMIT @limit";

    /// <summary>
    /// The issues with a parent that @identifiers name, as the child or as the parent. The audience and the tombstones hide the issue and the parent alike.
    /// It starts from the named issues (linear_issue_by_identifier, linear_issue_by_parent): every board read runs it, so it must not walk source_record.
    /// </summary>
    internal const string Subtasks =
        "WITH named AS (SELECT key, parent_id FROM linear_issue WHERE identifier IN (SELECT value FROM json_each(@identifiers))), " +
        "pairs (child, parent) AS (SELECT key, 'linear:issue/' || parent_id FROM named WHERE parent_id IS NOT NULL " +
        "UNION SELECT c.key, n.key FROM named n CROSS JOIN linear_issue c ON c.parent_id = substr(n.key, 14)), " +
        "visible AS NOT MATERIALIZED (SELECT i.key, i.identifier, i.state_type, r.title, r.state_raw FROM linear_issue i JOIN source_record r ON r.key = i.key WHERE " + Visible + ") " +
        "SELECT p.identifier, c.identifier, c.title, c.state_type, c.state_raw FROM pairs CROSS JOIN visible c ON c.key = pairs.child CROSS JOIN visible p ON p.key = pairs.parent " +
        "ORDER BY p.identifier, c.identifier";

    /// <summary>The issues <see cref="ListIssues"/> would page through, counted per state type; an issue with no state type counts under 'unknown'.</summary>
    internal const string CountIssues =
        "SELECT coalesce(i.state_type, 'unknown'), count(*) FROM linear_issue i JOIN source_record r ON r.key = i.key WHERE " + Visible + " " + IssueFilter + "GROUP BY 1";

    /// <summary>The issue whose identifier is @identifier ('ENG-12'); if a moved issue left two rows with it, the newest.</summary>
    internal const string GetIssueByIdentifier =
        "SELECT " + IssueColumns + " FROM linear_issue i JOIN source_record r ON r.key = i.key WHERE i.identifier = @identifier AND " + Visible + " ORDER BY i.updated_at DESC, i.key ASC LIMIT 1";

    /// <summary>Like <see cref="GetIssueByIdentifier"/> but reads past a tombstone; column 23 says whether the record is removed. A live row wins over a removed one with the same identifier.</summary>
    internal const string GetIssueDetailByIdentifier =
        "SELECT " + IssueColumns + ", r.removed_at IS NOT NULL FROM linear_issue i JOIN source_record r ON r.key = i.key WHERE i.identifier = @identifier AND " + VisibleEvenIfRemoved +
        " ORDER BY r.removed_at IS NOT NULL ASC, i.updated_at DESC, i.key ASC LIMIT 1";

    /// <summary>An issue's newest @limit comments past a tombstone, newest first.</summary>
    internal const string IssueCommentsEvenIfRemoved =
        "SELECT c.id, c.author_id, c.created_at, c.body, c.sindri, c.parent_id FROM linear_comment c JOIN source_record r ON r.key = c.issue_key " +
        "WHERE c.issue_key = @key AND " + VisibleEvenIfRemoved + " ORDER BY c.created_at DESC, c.id ASC LIMIT @limit";

    internal const string GetIssue = "SELECT " + IssueColumns + " FROM linear_issue i JOIN source_record r ON r.key = i.key WHERE i.key = @key AND " + Visible;

    internal const string IssueComments =
        "SELECT c.id, c.author_id, c.created_at, c.body, c.sindri, c.parent_id FROM linear_comment c JOIN source_record r ON r.key = c.issue_key " +
        "WHERE c.issue_key = @key AND " + Visible + " ORDER BY c.created_at DESC, c.id ASC";

    /// <summary>Assignments to the viewer that a sync saw (the owner's own save is not news to them), and state moves a sync saw on issues assigned to them, after a marker.</summary>
    internal const string SinceChanges =
        "SELECT ch.issue_key, i.identifier, ch.field, ch.\"old\", ch.\"new\", ch.at, ch.via, ch.old_name, ch.new_name FROM linear_issue_change ch " +
        "JOIN linear_issue i ON i.key = ch.issue_key JOIN source_record r ON r.key = ch.issue_key " +
        "WHERE ch.at > @marker AND " + Visible + " " +
        "AND ((ch.field = 'assignee' AND ch.via = 'feed' AND ch.\"new\" = @viewer) OR (ch.field = 'state' AND ch.via = 'feed' AND i.assignee_id = @viewer)) ORDER BY ch.at ASC, ch.seq ASC";

    /// <summary>Comments after a marker that someone else wrote and that hold an '@' or a profile path, newest first and capped: the mention test runs on them in code. The filter comes before the cap, so a run of plain comments cannot push a mention out.</summary>
    internal const string SinceComments =
        "SELECT c.id, c.author_id, c.created_at, c.body, c.sindri, c.issue_key, i.identifier FROM linear_comment c " +
        "JOIN linear_issue i ON i.key = c.issue_key JOIN source_record r ON r.key = c.issue_key " +
        "WHERE c.created_at > @marker AND (c.author_id IS NULL OR c.author_id <> @viewer) AND c.sindri = 0 AND (c.body LIKE '%@%' OR c.body LIKE '%/profiles/%') AND " + Visible + " ORDER BY c.created_at DESC, c.id ASC LIMIT @limit";

    internal const string ViewerNames = "SELECT name, display_name FROM linear_member WHERE id = @viewer";
}
