# Sindri (C#) — Review readiness, proofs, transcripts, and events

Part of the [Sindri C# contract](../sindri.md).

## Review readiness

`sindri review readiness <link> [--json]` gives the one readiness decision for a pull request (issue 5222). It runs in
the CLI's own process and never starts serve. It has no catalog row, route or MCP tool yet. Nothing acts on the decision:
drafts stay drafts until enforcement turns on.

The command does these steps:

1. Read the forge strictly (`IPullRequests.Observe`) and read the changed files. A reading that fails is an error.
2. Read the policy file `$AW_SINDRI_HOME/reviews/readiness-policy.json`. A missing file is revision 0 with no bot configured.
3. Read the newest review receipt and the project proof. Until their stores ship, each one is a hold.
4. Decide (`ReviewReadiness.Decide`). Ready means no hold.
5. Append the decision to `$AW_SINDRI_HOME/reviews/readiness/decisions.jsonl` (mode 0600), once per input digest.

Text output prints `ready:` or `held:`, then one line per hold: the code, who acts next, what they do and what Sindri saw.
The last line is `recorded: new` or `recorded: already`. The decision drops control and format characters from a
check name the forge sent and keeps at most 60 characters of it. `--json` prints `{decision, recorded}`.

Exit codes: 0 ready, 1 held, 2 a forge error or bad arguments.

### Review receipts

A receipt records that a reviewer session reviewed a pull request's exact diff (issue 5222). The review skill writes one
at the end of a run with `sindri review receipt write <link> [--json]`. Only a session Sindri launched may write one.

The command posts the link only, to `POST /sindri/reviews/receipts`. Serve then does these steps:

1. Refuse a caller that isn't a session with a launch (`SND-READY-006`). Serve already refuses an `X-Sindri-Launch` that names no open launch.
2. Take the reviewer id from the session id the host reported for that launch. Serve refuses a launch with none (`SND-READY-006`).
3. Read the target and the diff from the forge. An unreadable merge base or diff writes nothing (`SND-READY-007`).
4. Append the receipt to `$AW_SINDRI_HOME/reviews/receipts/<repoId>/<number>.jsonl` (mode 0600), once per receipt digest.

No commit names its session yet, so nothing proves the reviewer authored no commit in the diff. Every receipt therefore
has `authorsVerified: false`, and the readiness decision holds with `REVIEW-AUTHORS-UNVERIFIED`. The owner picks how
commits name their session (question q8). The command never starts serve. Exit codes: 0 recorded or already recorded,
1 serve not running, 2 refused or bad arguments.

## Attaching visual proofs

`sindri artifact attach --pr <number|link> [--repo owner/name] <file>... [--json]` posts PNG, SVG and HTML proofs to a
pull request (control plane hardening PR 6). A number needs `--repo`; a full link doesn't. A person, an agent session or an in-process
workflow may run it. The command never starts serve.

The CLI reads each file (5 MiB at most) and posts it to `POST /sindri/artifacts/attach`. Serve then does these steps:

1. Sanitize every file. One bad file refuses the call before the forge is touched (`SND-CLI-003`).
2. Hash the sanitized set: the digest of every `name:sha256` line, sorted. The marker is `sindri-artifact:<digest>`.
3. Post one comment on the pull request through the forge port, once per marker. The comment carries `<!-- sindri-artifact:<digest> -->`.
   Running the same set twice posts once and the second answer says `already posted`.

What the sanitizer does (`ArtifactSanitizer` in `Aw.Sindri.Core`):

- A PNG passes unchanged after a magic-byte check.
- An SVG is parsed as XML and rebuilt from an element and attribute allowlist. A DOCTYPE is refused, so no entity expands.
  Scripts, `on*` handlers, `foreignObject`, animation elements and anchors are gone. A `href`, `url()` or `@import` that
  isn't a `#fragment` or a raster `data:` image is gone.
- An HTML page is rewritten tag by tag from an allowlist. Scripts, styles, frames, forms, links and every attribute but
  a short text-layout list are dropped. An `img` keeps a raster `data:` source only.
- Text then passes through `Aw.Redaction`, and the forge adapter redacts the comment again.

It does not judge what a picture shows: a secret drawn into a PNG's pixels passes. It covers what a viewer could run or fetch.

A comment can't embed an uploaded image, and nothing is uploaded anywhere else. The comment lists each file with its name, size and
SHA-256. It embeds a sanitized SVG or HTML page as a fenced code block only when it is 60 KB or less. Larger pages and every PNG are listed only.
The inline preview strip of the decision sheet is not part of this slice: the decision payload has no `Artifacts` list yet.
Exit codes: 0 posted or already posted, 1 serve not running, 2 refused or bad arguments.

## Giving an agent a file

A person pastes a picture (`Ctrl+V`, `Cmd+V`, `Ctrl+Shift+V` or `Shift+Insert`) into an agent's terminal in the app, or drops a file on it. The app sends the bytes to `POST /sindri/attachments`, never a path: Sindri may run on another computer. Then the app pastes the stored path into that terminal with no Enter, so the person can add words. A text paste is unchanged. `Ctrl+V` with no picture and no file on the clipboard still goes to the agent as a key. In a card's terminal, a paste after the agent has ended keeps and sends nothing, and one line says that no agent runs here and nothing was sent.

The request is `{card?, session?, name?, bytes}` and the answer is `{id, path, held}`. A file is 20 MB at most. Only the owner at this computer may call it: an agent session, the home Mate and a paired device are refused. An app that is connected as a paired device can't send files.

Sindri names the file `att_<32 hex>.<ext>`. The extension comes from the first bytes, else from the original name. Nothing else of the original name is used. Files are mode 600 and folders 700, under `$AW_SINDRI_HOME/attachments/<owner>/`. The owner is:

| Terminal | Folder | Which sandbox reads it |
|---|---|---|
| A session Sindri launched for a workflow run that a board started for a card | the card id | the launches of that card |
| Another session Sindri launched | the launch id | that launch |
| A session started by hand and linked to a card | the card id | the launches of that card |
| The home Mate, and every other session | `mate` | none |

A path can hold digits, and a digit picks an option in a question. So Sindri answers `held: true` when the agent is asking something, when its screen shows no input box, or when the screen can't be read. The app then types nothing. It says the file is kept and names the file on its own line above the screen, so the question stays in sight. Copy gives the full path. The line stays until the person presses Done, and it is hidden while another session shows. An agent whose screen has no input box like Claude Code's is always held.

A sandbox hides Sindri's home and shows only its own folder, read-only. The call with `card` and no `session` puts the file in that card's folder.

## Transcripts

`sindri transcripts list` and `sindri transcripts show <ref>` read the local agent transcripts through `Aw.Transcripts`
(`docs/csharp/transcripts.md`). They run in the CLI's own process: they read files, need no control plane and never
start serve. An agent session may run them; neither verb has a catalog row, a route or an MCP tool.
Neither verb has a slice: like `WfValidateCommand`, the Host command calls `ITranscriptCorpus` directly.

| Verb | Prints | `--json` |
|---|---|---|
| `list [--since T] [--provider P] [--repo PATH] [--subagents]` | One line per session, newest first: ref, provider, last written, human turns, repo; a subagent names its parent | `TranscriptListView`: `since`, `fenced` (always false), `sessions[]` |
| `show <ref>` | The session's header, then each turn: role, time, line, an assistant turn's tools, the text indented | `TranscriptShowView`: `session`, `fenced`, `skippedLines`, `turns[]` |

`--since` takes `7d` (a whole number of days), a date (`YYYY-MM-DD`, midnight UTC) or an RFC 3339 time; the default
is 7 days. `--repo` is an absolute path, matched exactly against the session's main checkout. Subagents are listed
only with `--subagents`.

Turn text is untrusted. `show` wraps each turn's text in `<untrusted source="transcript">…</untrusted>` and sets
`fenced` unless a person runs it on a terminal (stdin and stdout both a terminal, and no `AW_SINDRI_LAUNCH` or
`AW_SINDRI_ONEOFF`: a session Sindri launched or started is never a person, #3466). The text is already scrubbed by the
corpus. Text output shows control bytes (ESC, BEL) as `\xNN`; newlines and tabs stay. Not covered: a session the owner
started by hand on a pty, with no Sindri variable, reads as a person and gets the text bare.

Exit codes: 0 ok, 1 an unknown ref, an unreadable file or two files with one ref (`AW-TRANSCRIPTS-002`..`004` on stderr),
2 usage (`SND-CLI-003`).

The roots are the corpus defaults, read by `AddTranscriptsInfrastructure(environment)` in `Composition`: `HOME`,
`AW_STATE_DIR` and `AW_SINDRI_HOME` (for the agent homes). No new environment variable.

## Proving it

Proving a phase isn't a user feature, so its recipe isn't here: it is in API spec §12 and the phase's plan. The
wrapper's modes are in the header of `scripts/sindri-prove.sh`, and the API golden harness is in
`tests/Aw.Sindri.Tests/ApiGoldens/`.

## A banner when something waits

A Needs You row that blocks work (a workflow's question or a decision) and has waited 20 seconds is told once (issue 3026). Serve looks every 5 seconds, so the banner comes 20 to 25 seconds after the row. A card whose agent has asked (a permission or input prompt) for 20 seconds is told the same way; a finished turn is not. Rows and cards that are due at the same look make one banner, and a card with both an asking session and a run's question counts once. A banner for one card says `"<title> waits for you."`, with no text of the question, and its click opens the board on that card with its terminal (`card/<board>/<card>`). A banner for several names the board, never the question; a row on no board names none, and the banner then says that only some are on the board. Its click opens the list; a single row on no card opens its run or decision. On Linux the click needs a `notify-send` that knows `--action`; it waits until the banner is closed or serve stops. An older one shows the banner with no click.

The rule (`Core/WaitingNotices/WaitingRule.cs`) stands apart from the banner: the banner is one `IWaitingTeller`, and the phone is meant to be the second. What was told is kept in `$AW_SINDRI_HOME/waiting-told.txt`, so a restart tells nothing twice.

The banner needs `terminal-notifier` on macOS and `notify-send` on Linux; `sindri doctor` says when it is missing. When macOS has notifications off for `terminal-notifier`, no banner shows and serve logs that once. Turn them on in System Settings > Notifications. Turn it off in Settings, or with `sindri profile set notifications.banners false`. The row is told all the same, only no banner shows. On Linux `notify-send` also shows the other desk notices that interrupt, and the switch does not turn those off.

## Event stream

API P5 (API spec §5). `GET /sindri/events` is the "go re-read" signal: the ledger's public events as server-sent events, for the app, `status --follow` and a prover's `curl -N` (`scripts/sindri-prove.sh curl --stream`). It carries no state to apply; a consumer re-queries the views the catalog's `invalidates` names.

- **Envelope.** `id` is the ledger sequence, `event` the type, `data` one `PublicEvent`: `{sequence, id, type, schemaVersion, occurredAt, actor, tenant, ring, item, correlationId, causationId, traceId, payload}`. On the stream, and on a session's `GET /sindri/ledger`, the payload is the catalog's public record for that type (fields it lacks are left out by construction); on a human's `GET /sindri/ledger` it is the whole stored payload. Either way every string is scrubbed and escaped (`SafeText`), so a terminal control sequence never reaches a reader. A payload that doesn't read as its public record is sent as `payload: null` and logged as a warning with its sequence and type (never the payload); the stream never stalls on one row. Only public types are sent: `command.handled` and `views.rebuilt` never appear.
- **Cursor.** `Last-Event-ID` when it holds a sequence, else `after`, else 0, so a reconnect resumes at n+1. A cursor past the ledger's head is a 400 `SND-CLI-003` before any frame, and so is a negative one ("after -1 is negative; a cursor is 0 or more"), on the ledger read too.
- **Filters.** `types=<glob,glob>` (each `a.b` or `a.*`, at most 16, else 400); `item=<id or tracker alias>`; `instance=<address>` (engine spec S1-D6). An item given by its id resolves through the ledger (its `item.created`), never the views, so an item created a moment ago works while the projector catches up; only an alias needs the views. An unknown item is a plain 404 `SND-ITEM-404` before the first frame. The cursor moves past rows a filter skipped.
- **`workflow.instance-changed`.** A derived frame, opted into by naming it in `types` (`types=workflow.instance-changed&instance=<address>`; a stream without it sends the raw rows as before): `event: workflow.instance-changed`, no `id` line, `data: {"instance":"T-1/step/1","state":"checks","cursor":4211}` (the address, the state after the change, the ledger sequence of the change). On a frame, re-query `GET /workflow/instances/{address}`; the frame's `state` is the authoritative new state, and the view (read live, with no ledger sequence) can lag the frame, so if its `state` is not yet the frame's, retry a few times with a short bounded backoff. Such a stream opens at the ledger head when it names no `after` and sends no `Last-Event-ID` (it sends no `id:` line, so a reconnect has none): on every (re)connect, open the stream first and then re-query the instances you show, because frames sent while you were away are lost (re-querying before the stream is open leaves a gap). An explicit `after=` is honored. It is sent for the mirrored rows that change an instance's view (`workflow.started`, `.transition`, `.refused`, `.shifted`, `.notified`, `.expired`; not `.injection`), once per instance per page read at its newest row, and never stored, so a views rebuild sends none. It is no ledger type, so `GET /events/catalog` has no row for it. Raw `workflow.*` rows go out only if the caller's other globs match them. Spec §5.6.
- **Session scope.** None: a session, a human and a service all see every public row (owner decision q93, 2026-10-23).
- **Wake.** The ledger signals each committed append (`ILedgerSignal`), waking the projector and every stream within milliseconds; the one-second poll remains the fallback. A full page reads again at once.
- **Ping.** A `: ping` comment line after 15 s without a write.
- **Errors.** A read error is sent as `event: error` with `data: {"code":"SND-…","detail":"…"}`, and the stream ends. A stop, or the client leaving, ends it without a frame and frees its slot.
- **Limits.** 64 open streams, the same for a human and a session; one more is a 429 `SND-API-012` (re-query every 5 s). The `sindri.streams` gauge counts the open ones by caller class.
- **Signal.** The ledger's `ILedgerSignal.Pulse` fires after the commit, never inside it and never for a replayed (already recorded) command.

`GET /sindri/ledger` pages the same envelopes for audits: `after` (past the head is a 400), `max` 1 to 10,000 (default 100), `item` and `type` (a glob list) as above; the answer is `{events, next}`, where `next` is how far the read looked, set after a full page or while the read stopped short of the head (a filtered page can be short and still have more; a `next` that leads to an empty page with no `next` is the end). Every caller, a session too, also gets the types outside the catalog's public ones, and every payload whole, public types included (an item's `body`, for one, which the public record leaves out), scrubbed and escaped. `command.handled` is an audit row, so it shows on `/ledger`, never on the stream. `sindri ledger` and `sindri status --follow` (Commands, above) are the CLI's clients.

