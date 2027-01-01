namespace Aw.Context.Infrastructure.Records;

/// <summary>The record store's SQL (context.db, migration 0018_s4_record_store). Values are always bound, never formatted in.</summary>
internal static class RecordSql
{
    /// <summary>A source's one place in its record feed lives in source_cursor under this repo, apart from the intent sync's own row at '*' (IntentSql.Synced merges its cursor with COALESCE; this row is replaced whole), so neither clobbers the other.</summary>
    internal const string CursorRepo = "records";

    /// <summary>The page commit's transaction is a write session, so the freed pages of every delete are zeroed (spec §4.5).</summary>
    internal const string SecureDelete = "PRAGMA secure_delete = ON";

    internal const string Existing =
        "SELECT version, text_hash, ruleset, blocked, removed_at, audience_key, updated_at, pull_facts FROM source_record WHERE key = @key";

    /// <summary>An unchanged record was read again: its sync time moves, nothing else (#4520).</summary>
    internal const string TouchSynced = "UPDATE source_record SET synced_at = @synced WHERE key = @key";

    /// <summary>A sync asked its feed for a stored record and got none back: its sync time moves, so the re-read asks for others next (#4520). Never a tombstone or another source's record.</summary>
    internal const string TouchAsked = "UPDATE source_record SET synced_at = @synced WHERE key = @key AND source = @source AND removed_at IS NULL";

    internal const string UpsertRecord =
        "INSERT INTO source_record (key, source, kind, repo, audience_key, title, url, author, state, state_raw, created_at, updated_at, closed_at, version, "
            + "text_hash, ruleset, blocked, removed_at, synced_at, health, due_at, description, pull_facts) " +
        "VALUES (@key, @source, @kind, @repo, @audience, @title, @url, @author, @state, @stateRaw, @created, @updated, @closed, @version, @hash, @ruleset, "
            + "@blocked, NULL, @synced, @health, @dueAt, @description, @pull) " +
        "ON CONFLICT (key) DO UPDATE SET source = excluded.source, kind = excluded.kind, repo = excluded.repo, audience_key = excluded.audience_key, title = "
            + "excluded.title, url = excluded.url, " +
        "author = excluded.author, state = excluded.state, state_raw = excluded.state_raw, created_at = excluded.created_at, updated_at = excluded.updated_at,"
            + " closed_at = excluded.closed_at, " +
        "version = excluded.version, text_hash = excluded.text_hash, ruleset = excluded.ruleset, blocked = excluded.blocked, removed_at = NULL, synced_at = "
            + "excluded.synced_at, health = excluded.health, due_at = excluded.due_at, description = excluded.description, pull_facts = excluded.pull_facts";

    internal const string DeleteLinks = "DELETE FROM record_link WHERE from_key = @key";

    internal const string InsertLink =
        "INSERT INTO record_link (from_key, to_ref, to_key, kind, title) " +
        "VALUES (@key, @toRef, COALESCE(@toKey, (SELECT key FROM source_record WHERE key = @toRef)), @kind, @title) ON CONFLICT DO NOTHING";

    /// <summary>A link that named this record before it was stored now resolves.</summary>
    internal const string ResolveInbound = "UPDATE record_link SET to_key = @key WHERE to_ref = @key AND to_key IS NULL";

    /// <summary>A chunk whose text hash is unchanged is left alone, so its vector stays; a changed one is rewritten in place and its vector goes by trigger.</summary>
    internal const string UpsertChunk =
        "INSERT INTO chunk (key, record, seq, text, tokens, text_hash, line_start, line_end) VALUES (@chunk, @key, @seq, @text, @tokens, @hash, @lineStart, "
            + "@lineEnd) " +
        "ON CONFLICT (record, seq) DO UPDATE SET text = excluded.text, tokens = excluded.tokens, text_hash = excluded.text_hash, line_start = "
            + "excluded.line_start, line_end = excluded.line_end " +
        "WHERE chunk.text_hash <> excluded.text_hash";

    internal const string DeleteChunksFrom = "DELETE FROM chunk WHERE record = @key AND seq >= @from";

    /// <summary>The queue row for the intent layer: new, or its version moved, so extraction runs again; the aliases the intent sync found stay.</summary>
    internal const string UpsertIntentRecord =
        "INSERT INTO intent_record (key, source, version, title, aliases, fetched_at, extracted_version, extraction_state, created_at) " +
        "VALUES (@key, @source, @version, @title, '', @at, NULL, 'queued', @created) " +
        "ON CONFLICT (key) DO UPDATE SET source = excluded.source, title = excluded.title, fetched_at = excluded.fetched_at, created_at = excluded.created_at,"
            + " " +
        "extracted_version = NULL, extraction_state = 'queued', version = excluded.version WHERE intent_record.version <> excluded.version";

    /// <summary>A tombstone and a blocked row keep only key, kind, state and times: the title becomes the key and the free text goes.</summary>
    internal const string Tombstone =
        "UPDATE source_record SET removed_at = @at, title = key, url = NULL, author = NULL, state_raw = NULL, description = NULL, pull_facts = NULL, "
            + "synced_at = @at WHERE key = @key AND source = @source AND removed_at IS NULL";

    internal const string ClearInboundTitles = "UPDATE record_link SET title = NULL WHERE to_key = @key";

    internal const string DeleteChunks = "DELETE FROM chunk WHERE record = @key";

    internal const string SavePosition =
        "INSERT INTO source_cursor (source, repo, cursor, last_sync, last_error, phase, backfill_cursor, backfill_before) VALUES (@source, 'records', @cursor,"
            + " @at, NULL, @phase, @backfill, @before) " +
        "ON CONFLICT (source, repo) DO UPDATE SET cursor = excluded.cursor, last_sync = excluded.last_sync, last_error = NULL, phase = excluded.phase, "
            + "backfill_cursor = excluded.backfill_cursor, backfill_before = excluded.backfill_before";

    // Only last_sync and last_error: the cursor, phase and backfill columns stay as the page commits left them.
    internal const string SaveOutcome =
        "INSERT INTO source_cursor (source, repo, cursor, last_sync, last_error) VALUES (@source, 'records', NULL, @at, @code) " +
        "ON CONFLICT (source, repo) DO UPDATE SET last_sync = excluded.last_sync, last_error = excluded.last_error";

    internal const string ReadOutcome = "SELECT last_sync, last_error FROM source_cursor WHERE source = @source AND repo = 'records' AND last_sync IS NOT NULL";

    internal const string ReadBackoff =
        "SELECT failures, next_try, last_commit, last_error_text FROM source_cursor WHERE source = @source AND repo = 'records'";

    internal const string SaveBackoff =
        "INSERT INTO source_cursor (source, repo, cursor, failures, next_try, last_commit, last_error_text) VALUES (@source, 'records', NULL, @failures, "
            + "@nextTry, @lastCommit, @errorText) " +
        "ON CONFLICT (source, repo) DO UPDATE SET failures = excluded.failures, next_try = excluded.next_try, last_commit = excluded.last_commit, "
            + "last_error_text = excluded.last_error_text";

    internal const string ReadIdentity = "SELECT source, user_ref, name, read_at FROM source_identity WHERE source = @source";

    internal const string WriteIdentity =
        "INSERT INTO source_identity (source, user_ref, name, read_at) VALUES (@source, @userRef, @name, @readAt) " +
        "ON CONFLICT (source) DO UPDATE SET user_ref = excluded.user_ref, name = excluded.name, read_at = excluded.read_at";

    internal const string BumpRecordStamp = "UPDATE store_epoch SET record_stamp = record_stamp + 1 WHERE id = 1";

    /// <summary>Compacts the full-text segments, so a deleted chunk's words don't outlive it in an old segment.</summary>
    internal const string OptimizeFts = "INSERT INTO chunk_fts (chunk_fts) VALUES ('optimize')";

    internal const string Columns =
        "key, source, kind, repo, audience_key, title, url, author, state, state_raw, created_at, updated_at, closed_at, version, text_hash, ruleset, blocked,"
            + " removed_at, synced_at, health, due_at, description, pull_facts";

    internal const string Get = "SELECT " + Columns + " FROM source_record WHERE key = @key";

    internal const string GetMany = "SELECT " + Columns + " FROM source_record WHERE key IN (SELECT value FROM json_each(@keys))";

    internal const string LinksOf = "SELECT to_ref, kind, title, to_key FROM record_link WHERE from_key = @key ORDER BY to_ref, kind";

    internal const string ChunksOf = "SELECT seq, text, tokens, text_hash, line_start, line_end FROM chunk WHERE record = @key ORDER BY seq";

    /// <summary>
    /// The keys a sync tick reads again (#4645): one row per due open pull request, no links. Due: the stored pull facts lack 'mergeable' or 'headRef' (or are no readable JSON, which reads as no facts), or the sync time is at or before @staleBefore.
    /// The sync time is fixed-width ISO text, so its text order is time order.
    /// </summary>
    internal const string DueForReread =
        "SELECT key FROM source_record WHERE source = @source AND kind = @kind AND state = @state AND removed_at IS NULL AND blocked = 0 " +
        "AND (pull_facts IS NULL OR NOT json_valid(pull_facts) OR json_extract(pull_facts, '$.mergeable') IS NULL OR json_extract(pull_facts, '$.headRef') IS "
            + "NULL OR synced_at <= @staleBefore) " +
        "ORDER BY synced_at, key LIMIT @limit";

    /// <summary>The list page: every filter is optional (a NULL parameter matches all), the keys come in ordinal order.</summary>
    internal const string List =
        "SELECT " + Columns
            + " FROM source_record WHERE (@source IS NULL OR source = @source) AND (@repo IS NULL OR repo = @repo) AND (@kind IS NULL OR kind = @kind) " +
        "AND (@states IS NULL OR state IN (SELECT value FROM json_each(@states))) AND (@removed = 1 OR removed_at IS NULL) AND (@after IS NULL OR key > "
            + "@after) ORDER BY key LIMIT @limit";

    /// <summary>
    /// A source's projects with their lead and issue counts (projects page spec §6.1): the projects by 'source_record_by_source', each issue count a probe of 'record_link_by_to_key' joined to the issue by its key.
    /// The audience mask is the lexical leg's: the record's audience is allowed, or the record itself is listed.
    /// </summary>
    internal const string ProjectFacts =
        "SELECT p.key, p.title, p.url, p.state_raw, p.health, p.due_at, COALESCE(p.updated_at, p.synced_at), p.closed_at, " +
        "(SELECT l.to_ref FROM record_link l WHERE l.from_key = p.key AND l.kind = 'led-by' ORDER BY l.to_ref LIMIT 1), " +
        "(SELECT l.title FROM record_link l WHERE l.from_key = p.key AND l.kind = 'led-by' ORDER BY l.to_ref LIMIT 1), " +
        "(SELECT COUNT(*) FROM record_link l JOIN source_record i ON i.key = l.from_key WHERE l.to_key = p.key AND l.kind = 'in-project' AND i.kind = 'issue' "
            + "AND i.state = 'open' AND i.removed_at IS NULL AND " + VisibleIssue + "), " +
        "(SELECT MAX(i.updated_at) FROM record_link l JOIN source_record i ON i.key = l.from_key WHERE l.to_key = p.key AND l.kind = 'in-project' AND i.kind "
            + "= 'issue' AND i.removed_at IS NULL AND " + VisibleIssue + "), " +
        "p.description " +
        "FROM source_record p WHERE p.source = @source AND p.kind = 'project' AND p.removed_at IS NULL AND p.blocked = 0 AND " + VisibleProject
            + " ORDER BY p.title, p.key";

    /// <summary>
    /// The pull requests a source's projects reach (projects page spec §4.5): through each project's visible issues, a 'relates' link from the issue to a stored PR (a GitHub attachment)
    /// or a PR's 'relates' link to the issue's 'known-as' key (the PR names it). Each pair once; the PR live, not withheld and visible. Probes 'record_link_by_to_key', the link primary key and 'record_link_by_to_ref'.
    /// </summary>
    internal const string ProjectPrs =
        "WITH issue AS (SELECT l.to_key AS project, i.key AS key FROM record_link l JOIN source_record i ON i.key = l.from_key " +
        "WHERE l.to_key IN (SELECT key FROM source_record WHERE source = @source AND kind = 'project') AND l.kind = 'in-project' AND i.kind = 'issue' AND "
            + "i.removed_at IS NULL AND " + VisibleIssue + "), " +
        "reach AS (SELECT s.project, a.to_key AS pr FROM issue s JOIN record_link a ON a.from_key = s.key AND a.kind = 'relates' WHERE a.to_key IS NOT NULL " +
        "UNION SELECT s.project, b.from_key FROM issue s JOIN record_link k ON k.from_key = s.key AND k.kind = 'known-as' JOIN record_link b ON b.to_ref = "
            + "k.to_ref AND b.kind = 'relates') " +
        "SELECT r.project, pr.key, pr.state, COALESCE(pr.updated_at, pr.synced_at) FROM reach r JOIN source_record pr ON pr.key = r.pr " +
        "WHERE pr.kind = 'pr' AND pr.removed_at IS NULL AND pr.blocked = 0 AND (pr.audience_key IN (SELECT value FROM json_each(@audiences)) OR (pr.key IN "
            + "(SELECT value FROM json_each(@records)) AND coalesce(pr.audience_key, '') NOT LIKE 'owner:%')) " +
        "ORDER BY r.project, pr.key";

    private const string VisibleProject =
        "(p.audience_key IN (SELECT value FROM json_each(@audiences)) OR (p.key IN (SELECT value FROM json_each(@records)) AND coalesce(p.audience_key, '') "
            + "NOT LIKE 'owner:%'))";

    private const string VisibleIssue =
        "(i.audience_key IN (SELECT value FROM json_each(@audiences)) OR (i.key IN (SELECT value FROM json_each(@records)) AND coalesce(i.audience_key, '') "
            + "NOT LIKE 'owner:%'))";

    internal const string ReadPosition =
        "SELECT cursor, phase, backfill_cursor, backfill_before FROM source_cursor WHERE source = @source AND repo = 'records'";

    internal const string ReadStamps = "SELECT record_stamp, delete_epoch FROM store_epoch WHERE id = 1";

    internal const string ReadVectors =
        "SELECT seq, key, model, text_hash, dim, vec FROM embedding WHERE space = @space AND seq > @after ORDER BY seq LIMIT @limit";

    /// <summary>The embed job's work list: chunks of live records with no vector of this model made from their current text, newest-updated record first.</summary>
    internal const string ChunksToEmbed =
        "SELECT c.key, c.text, c.text_hash FROM chunk c JOIN source_record r ON r.key = c.record " +
        "WHERE r.blocked = 0 AND r.removed_at IS NULL " +
        "AND NOT EXISTS (SELECT 1 FROM embedding e WHERE e.space = 'chunk' AND e.key = c.key AND e.model = @model AND e.text_hash = c.text_hash) " +
        "ORDER BY r.updated_at IS NULL, r.updated_at DESC, c.record, c.seq LIMIT @limit";

    /// <summary>A re-embed replaces the row (a new seq), but only for a chunk that still has the hash.</summary>
    internal const string ReplaceChunkVector =
        "DELETE FROM embedding WHERE space = 'chunk' AND key = @key AND model = @model AND EXISTS (SELECT 1 FROM chunk WHERE key = @key AND text_hash = @hash)";

    internal const string InsertChunkVector =
        "INSERT INTO embedding (space, key, model, text_hash, dim, vec) SELECT 'chunk', @key, @model, @hash, @dim, @vec WHERE EXISTS (SELECT 1 FROM chunk "
            + "WHERE key = @key AND text_hash = @hash)";

    internal const string ReplaceNodeVector = "DELETE FROM embedding WHERE space = 'node' AND key = @key AND model = @model";

    internal const string InsertNodeVector = "INSERT INTO embedding (space, key, model, text_hash, dim, vec) VALUES ('node', @key, @model, @hash, @dim, @vec)";

    internal const string DeleteVector = "DELETE FROM embedding WHERE space = @space AND key = @key";

    // A source's records, as the purge sees them: what the store holds and what the intent sync queued for it.
    private const string SourceKeys = "(SELECT key FROM source_record WHERE source = @source UNION SELECT key FROM intent_record WHERE source = @source)";

    private const string DecisionKeys = "(SELECT key FROM intent_decision WHERE record IN " + SourceKeys + ")";

    /// <summary>The purge's statements, in order; each binds only '@source'. Chunks are deleted explicitly so their triggers (full-text, vectors, epoch) run.</summary>
    internal static readonly string[] Purge =
    [
        "UPDATE record_link SET to_key = NULL, title = NULL WHERE to_key IN (SELECT key FROM source_record WHERE source = @source) AND from_key NOT IN "
            + "(SELECT key FROM source_record WHERE source = @source)",
        "DELETE FROM chunk WHERE record IN (SELECT key FROM source_record WHERE source = @source)",
        "DELETE FROM intent_conflict WHERE a IN " + DecisionKeys + " OR b IN " + DecisionKeys,
        "DELETE FROM intent_edge WHERE from_key IN " + DecisionKeys + " OR to_key IN " + DecisionKeys,
        "DELETE FROM intent_decision WHERE record IN " + SourceKeys,
        "DELETE FROM intent_link WHERE record IN " + SourceKeys,
        "DELETE FROM intent_record WHERE source = @source",
        "DELETE FROM source_cursor WHERE source = @source",
    ];

    /// <summary>What a purge would delete: the source's records, their chunks and the chunk vectors of those chunks.</summary>
    internal const string CountSourceRecords = "SELECT COUNT(*) FROM source_record WHERE source = @source";

    internal const string CountSource =
        "SELECT (SELECT COUNT(*) FROM source_record WHERE source = @source), " +
        "(SELECT COUNT(*) FROM chunk WHERE record IN (SELECT key FROM source_record WHERE source = @source)), " +
        "(SELECT COUNT(*) FROM embedding WHERE space = 'chunk' AND key IN (SELECT key FROM chunk WHERE record IN (SELECT key FROM source_record WHERE source "
            + "= @source)))";

    /// <summary>The live records (not removed, not blocked), and those with at least one chunk vector.</summary>
    // why: the nesting keeps the plan on chunk_by_record, then the embedding key; a joined EXISTS was planned embedding-first by space alone (#1951).
    internal const string CountLive =
        "SELECT (SELECT COUNT(*) FROM source_record WHERE removed_at IS NULL AND blocked = 0), " +
        "(SELECT COUNT(*) FROM source_record r WHERE r.removed_at IS NULL AND r.blocked = 0 " +
        "AND EXISTS (SELECT 1 FROM chunk c WHERE c.record = r.key " +
        "AND EXISTS (SELECT 1 FROM embedding e WHERE e.space = 'chunk' AND e.key = c.key)))";

    internal const string DeleteRecords = "DELETE FROM source_record WHERE source = @source";

    /// <summary>
    /// The lexical leg (spec §6.1): chunks that match, of records that are stored, not blocked and in an allowed audience. The mask is part of the query, so the limit
    /// is taken after it. A record with no audience matches only when @records lists its key (rule (c)).
    /// </summary>
    internal const string LexicalSearch =
        "SELECT c.key, r.title, c.line_start, c.line_end, bm25(chunk_fts) " +
        "FROM chunk_fts " +
        "JOIN chunk c ON c.id = chunk_fts.rowid " +
        "JOIN source_record r ON r.key = c.record " +
        "WHERE chunk_fts MATCH @match AND r.removed_at IS NULL AND r.blocked = 0 AND (r.audience_key IN (SELECT value FROM json_each(@audiences)) OR (r.key "
            + "IN (SELECT value FROM json_each(@records)) AND coalesce(r.audience_key, '') NOT LIKE 'owner:%')) " +
        "ORDER BY bm25(chunk_fts), c.id " +
        "LIMIT @limit";

    /// <summary>Whether the store holds any chunk at all, whatever its audience.</summary>
    internal const string AnyChunk = "SELECT EXISTS (SELECT 1 FROM chunk)";
}
