# Entity-Relationship Diagram -- SQLite stores

Every SQLite store in the toolkit is C#, opened through `Aw.Kernel.Data` (WAL, migrations embedded in the owning package
and never edited once merged, the schema version in `PRAGMA user_version`). The schemas are defined by those
migrations; this file is the map to them. The TypeScript ledger and code-index schemas that used to be drawn here left
with the TypeScript packages at the switch, and no TS state is migrated.

| Store | Path | Owner | Schema and contract |
|-------|------|-------|---------------------|
| Sindri ledger | `$AW_SINDRI_HOME/ledger.db` | `Aw.Sindri.Infrastructure` | `events`, `lease`, `outbox_commands`; `pair_codes`, `paired_devices`, `remote_state` and `remote_install` for remote access (migration 0032, `docs/sindri/remote.md`); Sindri is the only writer, hooks append to spool files instead (`docs/csharp/sindri.md` "State") |
| Sindri views | `$AW_SINDRI_HOME/views.db` | the projector | `projector_state` and one `view_<name>(key, row_json, seq)` table per view; derived, rebuilt from the ledger by `sindri views rebuild` (`docs/csharp/sindri.md`) |
| Sindri Messages | `$AW_SINDRI_HOME/messages.db` | `Aw.Sindri.Infrastructure` (`Messages/`) | Slack text: a cache plus owner state, never a view of the ledger, so `sindri views rebuild` does not touch it; its own migrations `Messages/Migrations/NNNN_*.sql` from 0001 (messages spec `docs/superpowers/specs/2026-11-12-sindri-messages-page-design.md` §8.1) |
| Temporal dev server | `$AW_SINDRI_HOME/temporal.db` | the pinned `temporal` binary | Not ours; the workflow engine's history (`docs/csharp/sindri-graph.md`) |
| Code index | per repo, under the Sindri home | `src/CodeIndex` | Symbols, callers and callees; derived data (`docs/csharp/code-index.md`) |
| Context store | `$AW_SINDRI_HOME/context/context.db` | `Aw.Context.Infrastructure` | The graph, the intent layer, repo docs and the record store below; migrations `Store/Migrations/NNNN_*.sql` (spec `docs/superpowers/specs/2026-10-27-sindri-owned-index-design.md` §4) |
| Judge decisions | `$AW_STATE_DIR/judge/decisions.sqlite` | `Aw.Judge.Infrastructure` | `decisions`, `decision_details`, `failures`, `briefs` (`docs/csharp/judge.md` "State") |

`$AW_SINDRI_HOME` defaults to `$AW_STATE_DIR/sindri-app`.

## Sindri Messages (`messages.db`)

Migration 0001 (`messages`). Cache tables, rebuilt by a re-sync: `conversations`, `users`, `messages` and `messages_fts` (FTS5 over `messages.text`,
external content, `unicode61 remove_diacritics 2`, kept in step by triggers). `thread_state` mixes owner columns (`follow`, `later`, `title_override`)
with derived ones (`my_last_ts`, `newest_ts`, `newest_user`, `needs_reply`, `gist`, `gist_key`, `text_expired_at`). Owner state: `drafts` and the
`outbox` rows not yet sent (`origin` and `created_at` serve the daily send cap). A thread is the pair (`conversation`, `thread_root`): a channel
thread's root ts, or `''` for a DM or group DM, whose row is the conversation. No backup is taken before an upgrade: it would hold text that
retention and purge never reach.

```mermaid
erDiagram
    conversations ||--o{ messages : "conversation (cascade)"
    messages ||--|| messages_fts : "id = rowid (triggers)"
    conversations ||..o{ thread_state : "conversation (no FK: a search hit may flag an unfetched thread)"
    conversations ||..o{ drafts : "conversation"
    conversations ||..o{ outbox : "conversation"
    messages {
        int id PK
        text conversation FK
        text ts "UNIQUE with conversation"
        text thread_root "root ts, or '' for a DM"
        text text
        int mine
        int names_me
    }
    thread_state {
        text conversation PK
        text thread_ts PK
        int later
        int follow
        int needs_reply
        text gist
        text text_expired_at
        int rev
    }
    outbox {
        text act_id PK
        text origin
        text created_at
        text state
    }
```

The nightly `messages-retention` pass deletes messages older than 30 days (`messages.retain.days`) and their FTS rows, except in a thread that is in
Needs reply, snoozed (read from the ledger's `home.row.*` events) or has owner state; a kept thread keeps 20 messages around it, and any skip ends at
180 days, when its `thread_state` row gets `text_expired_at`.

## Context store (`context.db`)

Tables by migration: `source_cursor`, `doc`, `doc_chunk` (0001, the repo-docs snapshot, kept until the repo-docs feed has re-read the docs); `node`, `edge` and their evidence, aliases and the map versions (0002 and later: the graph); `intent_record`, `intent_link`, `intent_decision`, `intent_edge`, `intent_conflict` (0006, the intent layer; `intent_record.key` is the same string as `source_record.key`); `change_stamp` (0008) and `stamp_intent` (0009), the counters the graph and intent caches watch. The record store is migration 0018 (`s4_record_store`):

```mermaid
erDiagram
    source_record ||--o{ record_link : "from_key (cascade)"
    source_record ||--o{ chunk : "record (cascade)"
    chunk ||--o| embedding : "key, space = chunk (by trigger)"
    source_record {
        text key PK "linear:issue/uuid, github:pr/owner/repo/n, repo:repo/path"
        text source "linear, github, slack, repo-docs"
        text kind "doc, issue, pr, project, message, comment, code"
        text repo "profile repo, or null"
        text audience_key "repo:o/r, linear:team, slack:channel, owner:library; null is visible to no session; an owner: record is read only by the owner, never through a link"
        text title "scrubbed; the key when blocked or removed"
        text url "allowed scheme and host, no query or fragment"
        text author "scrubbed display name"
        text state "open, closed, merged, draft, canceled, done"
        text state_raw "the source's own word"
        text created_at
        text updated_at
        text closed_at
        text version "updatedAt, or a git blob id"
        text text_hash "sha-256 of the scrubbed text"
        text ruleset "the scrub ruleset"
        int blocked "0 or 1: text withheld, no chunks"
        text removed_at "tombstone"
        text synced_at
        text health "project health word (migration 0020), or null"
        text due_at "project due day, yyyy-MM-dd (migration 0020), or null"
        text pull_facts "a GitHub PR's JSON {requestedReviewers, headSha, reviews[{login, commit, newCommits}]} (migration 0030), or null"
    }
    source_identity {
        text source PK "linear"
        text user_ref "linear:user/id, what a led-by link points at"
        text name
        text read_at
    }
    record_link {
        text from_key PK
        text to_ref PK "a record key, path:repo/path, or a url"
        text kind PK "parent, blocks, duplicates, relates, closes, attachment, review-of, replies-to, in-project, touches, led-by"
        text to_key "set when to_ref resolves to a stored record"
        text title
    }
    chunk {
        int id PK
        text key UK "record key#seq"
        text record FK
        int seq "unique with record"
        text text "scrubbed"
        int tokens
        text text_hash "what an embedding's hash is compared with"
        int line_start
        int line_end
    }
    embedding {
        int seq PK "autoincrement: the cache reads seq greater than its last"
        text space "chunk or node (unique with key and model)"
        text key "a chunk key, or a graph node key"
        text model
        text text_hash
        int dim
        blob vec "float32 little-endian, L2-normalised"
    }
    store_epoch {
        int id PK "always 1"
        int delete_epoch "moves on any embedding delete"
        int record_stamp "moves once per committed page or embed batch"
    }
```

`chunk_fts` is an FTS5 table over `chunk.text` (external content, `unicode61`), kept by the triggers `chunk_fts_ai`, `chunk_fts_ad` and `chunk_fts_au`. `chunk_ad` and `chunk_au` delete a chunk's vector when the chunk goes or its text changes; `embedding_ad` moves `store_epoch.delete_epoch` on every vector removal. Migration 0020 (`project_fields`) adds `source_record.health` and `due_at`, the `source_identity` table (the owner's user per source, one row each), and resets the `linear` record feed's `source_cursor` row (`repo = 'records'`) to phase `recent` with no cursor, backfill cursor or backfill bound. `source_cursor` gains `phase` and `backfill_cursor`; a source's one position is its row with `repo = '*'`.

Migration 0030 (`s2b_pull_facts`) adds `source_record.pull_facts`: one JSON text on a GitHub PR's row with its requested reviewer logins (people only, never a team), its head sha and, for an open PR, each reviewer's latest reviewed commit with the number of commits the head is ahead of it (`newCommits` is null when a force-push dropped the commit). It is NULL for every other record, for a blocked record and for a tombstone, and `Text` and search don't see it. It is a column and not a table because the facts are one-to-one with the row and always read and written with it. The migration also invalidates GitHub PR rows (version `''`) and resets the `github` record feed's `source_cursor` row (`repo = 'records'`) to phase `recent`, so the next sync re-reads every PR once, the way 0029 did.

Migration 0031 (`s1_review_library`) adds the design-doc library's four tables (PR review page spec 2026-11-04 §5.3). They are written through the generic side-rows seam (`RecordWrite.Side`, one `ISideRowWriter` per source; the design-doc and PR-claim writers are the first) by `IRecordStore.Commit` in the same transaction as the record they hang off, and rewritten when they differ even if the record is unchanged, so no reader sees a doc without its items:

```mermaid
erDiagram
    source_record ||--o| design_doc : "doc_key (cascade)"
    design_doc ||--o{ design_doc_item : "doc_key (cascade)"
    design_doc ||--o{ design_doc_ref : "doc_key (cascade)"
    source_record ||--o{ design_doc_claim : "pr_key (cascade)"
    design_doc {
        text doc_key PK "the doc record's key: repo:repo/path or doc:root/path"
        text root "repo:name, or the library root"
        text scope "root; in the aw root also the repo slug, aw/slug"
        text doc_id "front matter id; null for a doc with errors or a blocked one"
        text kind "spec, plan, ..."
        text status
        text project
        text repos "json array of owner/name"
        text issues "json array"
        int parser_version "DesignDocParser.Version"
        text errors "json array of {code, line, message, fix}"
    }
    design_doc_item {
        text doc_key PK
        text item_id PK "REQ-7, Ph2, TP-1, or a section anchor"
        text item_kind "section, phase, requirement, acceptance, testPlan, task"
        text parent_id
        int line_start
        int line_end
        text text "capped at 4000 characters, from the scrubbed text"
    }
    design_doc_ref {
        text doc_key
        text from_item "null when the ref starts at the doc"
        text to_ref "item id, doc id#item, or doc:root/id#item"
        text kind "verifies, relates, blocks"
        int line "the ref's line in the doc, migration 0034; 0 = stored before it, read as no line"
    }
    design_doc_claim {
        text pr_key PK "the PR record's key"
        text ref PK "as written in the PR's Covers: line"
    }
```

`design_doc` has `INDEX(scope, doc_id)`, not unique: who owns a shared doc id is decided on read. `design_doc_ref` has `INDEX(to_ref)` and `design_doc_claim` has `INDEX(ref)`. Claims carry no resolved columns: they resolve on read. Records are soft-deleted, so a foreign-key cascade never fires on removal: `Commit` deletes the rows itself in the transaction that sets `removed_at` (cascade covers only `Purge`). A doc record with no `aw-doc` front matter has no `design_doc` row. A doc the scrubber blocks has one, with the error "blocked" and no items. Itemized doc records (kind `doc` of `repo-docs` and `library`) store their scrub ruleset followed by `+aw-doc-p<parser version>`, so the repo-docs feed's per-doc check sees an old parse and re-emits the doc with no new commit. The migration also invalidates GitHub PR rows and resets the `github` record feed, as 0030 did, so every PR body is read for its `Covers:` line once.

The rows are read through `ILibraryStore` (`SqliteLibraryStore`), which joins `design_doc`, `design_doc_item` and `design_doc_claim` to their live `source_record` (`removed_at IS NULL`) and returns the record's `audience_key` beside each row; `IContextLibrary` applies `AudienceScope.Allows` to it, so the audience rule lives in one place. A doc, its items and its refs are read through the doc record's audience; a claim needs its PR record's audience and the audience of the doc it resolves to. A doc that holds `owner:library` (a `library` doc whose `repos:` does not name exactly one synced repo) is visible only to the owner's scope, which always adds that key.

Migration 0041 (`s1l_linear_initiatives`) adds what the Linear filters offer beyond a team's own lists (issue 5257). The same tick step that writes the pickers' lists replaces the projects as one set and the initiatives as another:

```mermaid
erDiagram
    linear_project ||--o{ linear_project_team : "project_id"
    linear_team ||--o{ linear_project_team : "team_id"
    linear_initiative ||--o{ linear_initiative_project : "initiative_id"
    linear_project ||--o{ linear_initiative_project : "project_id"
    linear_initiative |o--o{ linear_initiative : "parent_id"
    linear_project {
        text id PK "Linear's"
        text name
        text state "the type of its status"
        text lead_id "a user id, or null"
    }
    linear_project_team {
        text project_id PK
        text team_id PK "a team the profile doesn't read too"
    }
    linear_initiative {
        text id PK "Linear's"
        text name
        text status
        text owner_id "a user id, or null"
        text parent_id "or null"
    }
    linear_initiative_project {
        text initiative_id PK
        text project_id PK "its own projects, not its children's"
    }
    linear_lookup_part {
        text part PK "teams, projects or initiatives"
        text synced_at "the last whole read"
        text code "the error of a failed read since then, or null"
    }
```

The links carry no foreign keys: a project may name a team the profile doesn't read, and an initiative a project or parent the key can't see. A failed read writes only `linear_lookup_part.code`. A changed `linear_workspace.url_key` deletes every team, list, project, initiative and part row in the transaction that stores the new key.

Migration 0034 (`s1_library_ref_line`) adds `design_doc_ref.line`, so SND-LIB-015 from the stored read names the ref's real line (#2189).

Migration 0033 (`s1_library_links`) adds `design_doc.parent` and `design_doc.supersedes` (the front matter's values as written). The library read decides SND-LIB-015 and -016 from them, the items and the refs of the docs the caller may read, with the same `DesignDocScope` that `library validate` runs; nothing about the result is stored (#2181).

Migration 0032 (`linear_hub`) adds the Linear hub's tables (Linear hub spec 2026-11-04 §4.1, §4.2). An issue's fields, newest comments and assignee/state changes go through the same side-rows seam (`LinearSideRows`, the `linear` writer) in the transaction that stores the issue record; the pickers' lists are written by the issue feed's lookups tick step, one team at a time:

```mermaid
erDiagram
    source_record ||--o| linear_issue : "key (cascade)"
    linear_issue ||--o{ linear_comment : "issue_key (cascade)"
    linear_issue ||--o{ linear_issue_change : "issue_key (cascade)"
    linear_team ||--o{ linear_state : "team_id"
    linear_team ||--o{ linear_cycle : "team_id"
    linear_team ||--o{ linear_member : "team_id"
    linear_team ||--o{ linear_label : "team_id"
    linear_issue {
        text key PK "the issue record's key: linear:issue/uuid"
        text team_id
        text identifier "ENG-12"
        text state_id
        text state_type "triage, backlog, unstarted, started, completed, canceled"
        text assignee_id
        int priority "0 to 4"
        real estimate
        text cycle_id
        text project_id
        text parent_id
        text labels "json array of label ids"
        text due_date
        real sort_order
        text updated_at "Linear's"
        text description "scrubbed, at most 65536 characters; the withheld marker when the scrubber blocked it"
    }
    linear_comment {
        text id PK "Linear's"
        text issue_key FK
        text author_id
        text created_at
        text body "scrubbed, at most 8000 characters"
        int sindri "1: Sindri's marker line, written by the write key's user"
    }
    linear_issue_change {
        int seq PK
        text issue_key FK
        text field "assignee or state"
        text old "a user id or a state id"
        text new
        text at "when Sindri saw it"
        text via "feed or write-through"
    }
    linear_team {
        text id PK
        text key "ENG"
    }
```

`linear_issue` has `INDEX(assignee_id, state_type)`, `INDEX(project_id)` and `INDEX(cycle_id)`. The newest 50 comments per issue are kept. A replace logs a change row for the assignee and for the state when the new `linear_issue` row differs from the stored one; an issue with no stored row (the first `;f3` re-save, or one that came back after a tombstone) logs none, and `via` is `write-through` only for a field the write itself sent. Rows older than 30 days are deleted by the same commit. `Commit` removes an issue's rows in the transaction that tombstones it, and every read joins `source_record` with `removed_at IS NULL`, the record's audience and `blocked = 0`. `linear_state`, `linear_cycle`, `linear_member` and `linear_label` are keyed `(team_id, id)` (a member or label can belong to several teams) and replaced per team in one transaction. The migration resets the `linear` record feed's `source_cursor` row to phase `recent`, as 0020 did, so the feed's `;f3` format is read once.

## `telemetry.db` (GH-5696 Ph1)

Stored at `$AW_SINDRI_HOME/telemetry.db` in WAL mode (`busy_timeout = 5000`, `OwnerOnly` `0700`/`0600`).

The database uses 0 for aborting, 1 for held, 2 for settled and 3 for aborted.
Startup moves held reservations to aborting. Both states count toward the UTC day's outstanding reservations.
The proxy writes the call and settles its reservation in one transaction. The original writer also used
2 for interrupted reservations. Existing rows retain their values because that writer left no way to distinguish them from settled calls.

- `quota_reservations`: `(id TEXT PRIMARY KEY, run_id TEXT NOT NULL, utc_day TEXT NOT NULL, worst_micro_usd INTEGER NOT NULL, actual_micro_usd INTEGER NOT NULL DEFAULT 0, state INTEGER NOT NULL, expires_at INTEGER NOT NULL, created_at INTEGER NOT NULL, updated_at INTEGER NOT NULL)`
- `proxy_calls`: `(request_id TEXT PRIMARY KEY, launch_id TEXT NOT NULL, provider TEXT NOT NULL, model TEXT NOT NULL, input_tokens INTEGER NOT NULL DEFAULT 0, output_tokens INTEGER NOT NULL DEFAULT 0, cache_read_tokens INTEGER NOT NULL DEFAULT 0, cache_write_tokens INTEGER NOT NULL DEFAULT 0, cost_micro_usd INTEGER NOT NULL DEFAULT 0, reservation_id TEXT REFERENCES quota_reservations(id), error_summary TEXT, created_at INTEGER NOT NULL)`
- `quota_grants`: `(id TEXT PRIMARY KEY, launch_id TEXT NOT NULL, reservation_id TEXT REFERENCES quota_reservations(id), max_micro_usd INTEGER NOT NULL, consumed_at INTEGER, created_at INTEGER NOT NULL)`
