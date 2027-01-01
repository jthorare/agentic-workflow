# Sindri (C#) — Session and workflow errors

Part of the [Sindri C# contract](../sindri.md).

## Errors (sessions and workflows)

| Code | When |
|---|---|
| `SND-SESSION-001` | One of the session collector's sources failed, a source's read ran past its share of the pass ("The tmux source was too slow in the last pass"), or a pass overran its 500 ms budget: a problem row beside a normal list, never an exception message (collector CO-2a). In a pass where a source fails or is late, a session keeps what the same process (pid and start time) had from that source: its id, directory, environment and tmux pane (#6542). A pane is kept only under the same tmux server process. A tmux server's socket path is read once for each server process, on its own part of the pass budget. An empty environment, directory or list of open files does not replace a kept one, since macOS answers a failed `lsof` or `sysctl` with nothing. A terminal opens, types and resizes only on the tmux server the scan saw the session under; another server on the same socket answers "gone". A state from `claude-records` or `fleet-states` counts only in the pass that read it: the idle sweep never acts on a kept one. A session that is missing after a late `tmux`, `unix-sockets`, `open-files` or process read is "can't tell yet", not gone. A late `open-files` or `unix-sockets` read counts there only when a listed session lost its name for it: an agent with no conversation id whose open files would give one, or a tmux session whose socket nothing else names. Otherwise the row is listed and an ended agent is still proven gone, so its card can be woken. On macOS one `lsof` reads the open files of all agents and one their directories, because an `lsof` for one process takes as long as one for all. A read that outlasts its share goes on, and the next pass takes its answer instead of starting again. A tmux that answers is believed at once, and nothing is kept for a process that left the process table. A failed source is a health problem; a slow read is listed and leaves the health as it was (#4603) until the source is late on three passes in a row (6 s at the 2 s pass): then its row reads "The tmux source has been too slow since 2026-11-30 14:03:07 UTC" and is a health problem. One on-time read starts the count again (#4649) |
| `SND-CHAT-001` | Nothing can be typed into the session: it ended, has no chat, runs outside Sindri's own tmux server, or its terminal takes no input (503) |
| `SND-CHAT-002` | The message or the place belongs to another conversation than the session has now (409) |
| `SND-CHAT-003` | The agent shows a list to pick from, so nothing was typed (409; answer in its terminal) |
| `SND-CHAT-004` | The message id was used for another message, or is too old (409; send with a new id) |
| `SND-CHAT-005` | `sessions/messages.json` can't be read or saved, so nothing was typed (503) |
| `SND-CHAT-006` | The place in `before` is not one in the transcript, or the transcript can't be read (409; ask again without `before`) |
| `SND-CHAT-007` | Sindri can't read the agent's screen right now; nothing was sent (try again) |
| `SND-CHAT-008` | A draft stands in the agent's input box; nothing was typed (409; send or clear it in its terminal) |
| `SND-CHAT-009` | The agent's prompt reads letters as commands (vim keys) and did not go back to text; nothing was typed (409) |
| `SND-SESSION-002` | The session collector can't run here; the `detail` is `unsupported-platform`, `proc-unreadable` or `disabled`, and only these replace the list (collector CO-2a; the routes `GET /sessions` and `GET /sessions/{provider}/{id}` answer it, CO-3) |
| `SND-SESSION-003` | A test override (`AW_SESSIONS_PROC_ROOT`, `AW_SESSIONS_CLAUDE_DIR`) is set in this run: informational, one problem row beside a normal list; pruning of hook files is off and focus answers `copy` (collector CO-2a) |
| `SND-SESSION-404` | No live session has that ref or it has ended (the same answer for both; collector CA-5, CO-3) |
| `SND-AGENT-012` | A one-off start named a repo that is not in the profile, or whose folder is gone (400) |
| `SND-AGENT-013` | The agent is not installed or not signed in; the message carries the sign-in command (400) |
| `SND-AGENT-014` | The worktree could not be made (git failed, or wrote nothing for 60 s or wasn't done after 30 min: start it again), tmux is not installed, too old or not answering, or tmux did not start the session in 4 s; the half-made session and worktree were removed, the worktree unless it holds files (503) |
| `SND-AGENT-017` | The prompt is over 8,000 characters (400) |
| `SND-AGENT-020` | Sindri can't tell yet whether the session is there: no scan has finished, the last one couldn't look, or tmux took too long (WebSocket close 4017; a client tries again) |
| `SND-AGENT-018` | The one-off worktree was not removed: it has changes, no start recorded it, or its session still runs (409) |
| `SND-SESSION-409` | The session at that ref is a different process than the caller looked at (`expectStartedAt` differs; collector CA-5; the preview read, CO-7a, answers it, and `FocusSession` will, CO-4a) |
| `SND-WT-001` | A worktree request isn't valid (400): `BaseCommit` isn't a full 40-character lower-case hex sha (a ref or a short sha), `RepoRoot` or `Path` isn't absolute, the branch is empty, has a space or starts with `-`, or the path is inside another linked worktree. `sindri worktree create` refuses with it a branch name or a `--base` it can't take, `HEAD` and `@` as a base included. The host commit (`IHostGitCommit`) refuses with it too: a bad message (empty, over 64 KiB, control characters, a `Signed-off-by` or `Sindri-*` trailer), a bad path (absolute, `..`, a leading `-` or `:`, inside `.git`, through a symlink), a worktree reached through a symlink or not git's top level, or a file to commit (changed, new or already staged) whose `filter` attribute names a driver (Git LFS, git-crypt, or the empty name of `filter=`, which git runs as a `[filter ""]` driver), since the host runs no filter. It also refuses a repo whose git config has a filter driver with `=` or non-UTF-8 bytes in its name, since `git -c` can't empty that driver |
| `SND-WT-002` | The worktree path is already a worktree of another branch or at another commit, the branch is checked out in another worktree, or the branch exists at a commit other than the base: nothing is reset or moved, and the engine parks on this (409). `sindri worktree create --base` also prints it, with exit 2, when an older control plane made the tree without the base |
| `SND-WT-003` | git failed: the command failed, the repo is missing, the sha isn't a commit of it, or the path isn't a worktree on remove; the engine fails on this (503) |
| `SND-WT-004` | `Remove` found uncommitted or untracked files in the worktree, or (`sindri worktree remove` and `sweep`, a clove clone) commits that are not pushed, and left it as it is. Also a folder without `.git` that a cut-off remove left: a remove and a create both leave it, because nothing can check what is in it. Also a changed file marked assume-unchanged or skip-worktree (409) |
| `SND-WT-005` | The worktree quota is used up: a session holds 3 tracked worktrees, or the repo holds 64; a record whose folder is gone does not count (409; D13) |
| `SND-WT-006` | No tracked worktree has that id; a release takes the `wt_` id from `sindri worktree list`, never a path (404; D13) |
| `SND-WT-007` | A process still works in the worktree (Linux `/proc` scan), so it is not removed. Also: another remove is deleting the tree right now, so a second remove, a sweep and a create in its folder are refused until it ends. Also: the tree was made again since the remove looked at it, and the new tree stays. Also: a rebase, merge, cherry-pick, revert or bisect is under way in it and `git status` shows no changes (409; D13) |
| `SND-WT-008` | The base of `sindri worktree create --base` (MCP `base`) is not a commit of the repo as it is now. Nothing is fetched and nothing is made: fetch it first, or name a commit sha, a branch or `origin/<branch>` (404; #5154) |
| `SND-WT-009` | The worktree registry file (`<home>/worktrees/registry.json`) is damaged or cannot be read: no worktree write (`create`, `remove`, `sweep`) runs, the file is left untouched, and the detail names its path (503; #5476) |
| `SND-WT-011` | A launch's worktree changes a Terraform root (a directory with `backend.tf` or `.terraform.lock.hcl`) that another active worktree of the repo already changes, so the `run_agent` step fails before the session starts and the message names the root and the other branches. Two applies on one state must not run side by side. A shared file in code only warns (`collision.detected`, severity `warning`) and never blocks. The check reads what the `worktree-collision-radar` service last saw, starts no git call, and lets the launch go when the radar has no data for that folder (409; #5511) |
| `SND-SECRET-001` | A secret pointer is malformed: no scheme, an unknown scheme, or a bad target. Expected `env:NAME`, `file:/absolute/path`, `keychain:<service>/<account>` or `op:<vault>/<item>/<field>`; the message names only the scheme, never the text after it (it may be a secret pasted by mistake) |
| `SND-SECRET-002` | A secret pointer doesn't resolve: the variable is unset or empty, the file is missing or empty, the keychain (macOS `security`, Linux `secret-tool`) or 1Password entry is missing, `security`, `secret-tool` or `op` isn't on PATH or ran past its timeout (5 s, 30 s), or `keychain:` is used on any other OS. On Linux `secret-tool` exits 1 both for a missing entry and when no D-Bus session or keyring is reachable, so `sindri serve` must run in the login session. The message names the pointer and the fix, never a value |
| `SND-SECRET-003` | A `file:` pointer is unsafe: the file has group or other permission bits (it must be 0600 or stricter) or isn't a regular file (a symbolic link, even to a 0600 file, or a directory; only the last path segment is checked) |
| `SND-SECRET-004` | A secret couldn't be stored: neither the OS secret store (macOS `security`, Linux `secret-tool`) nor the owner-only file under the Sindri home took it (what `sindri index connect` writes the token to). The message says which store failed; never the value. |
| `SND-VIEW-001` | The views are stalled or can't be updated: the projector stalled on an event (logged with its sequence and type), or it can't run (views.db or the ledger can't be used). `sindri views rebuild` clears an event stall or a views.db cause; `sindri doctor` diagnoses a ledger cause |
| `SND-JOB-404` | No job has that id (404; API P6) |
| `SND-JOB-409` | Three causes, all 409: <ul><li>a job of that kind and key is already running: the error carries `runningJob: "JOB-…"`, and only this cause does;</li><li>a scheduled run of the service is in flight (`RunService`): no job exists yet, so no `runningJob`;</li><li>`CancelJob` met a job that already ended: no `runningJob`.</li></ul>Each detail is a sentence with a fix hint (API P6) |
| `SND-JOB-001` | The process stopped while the job ran. Only ever a job's `code` (the recovery pass writes it at the next start), never an HTTP response (API P6) |
| `SND-JOB-002` | Too many jobs are running (8) (429; API P6) |
| `SND-JOB-003` | The job is not waiting for a model harness (409; `ResumeJob`) |
| `SND-JOB-004` | A refresh job wrote no progress line for 30 min and was ended as timed out (`RefreshContextMap`; never retried; a job that keeps writing lines is never cut off) |
| `SND-SVC-404` | No service of the live profile, and no built-in, has that name (404; API P6) |
| `SND-OBS-004` | An outcome result payload carries a contract version this build does not read (`OutcomeCohort.Read`; issue 5262). The payload is refused whole |
| `SND-OBS-005` | An outcome metric definition or its bounds can't be counted (`OutcomeCohort.Count`): the numerator is not success or failure, the version is below 1, the minimum sample is below 0, the horizon is not above zero, the window or cutoff time is not UTC, the window ends at or before its start, or the cutoff is below 0 |
| `SND-GRAPH-140` | `POST /sindri/workflow-runs/{run}/nodes/{node}/resume` saw a stale or missing `questionSequence` compared to the open `workflow.question` in the ledger (409; issue 5252) |
| `SND-GRAPH-141` | The open `workflow.question` already expired (`timeoutAt` passed or node timed out); nothing was delivered and prior evidence was preserved (409; issue 5252) |
| `SND-GRAPH-142` | The tracked worktree's branch changed (or became detached/missing) compared to `expectedBranch`; nothing was delivered and prior evidence was preserved (409; issue 5252) |
| `SND-GRAPH-143` | The bound or item-linked board card is paused (`handsOff`), missing, or moved from `expectedCardVersion`; nothing was delivered (409; issue 5252) |
| `SND-GRAPH-144` | The workflow was archived, paused, or replaced by another revision, or the run/node attempt changed; nothing was delivered and prior evidence was preserved (409; issue 5252) |
| `SND-GRAPH-145` | Another client already claimed (`workflow.resume.requested`) or answered (`workflow.answered`) this question version; zero duplicate continuation (409; issue 5252) |
| `SND-GRAPH-146` | Exact-once workflow resume is turned off via `AW_SINDRI_NO_WORKFLOW_RESUME=1`; existing cards, decisions and history are untouched (503; issue 5252) |
| `SND-GRAPH-147` | A `workflow_call` gave a `requestId` that this caller already used for a run of another workflow or with other inputs; nothing was started (409; issue 6774) |
| `SND-GRAPH-148` | The `inputs` of a `workflow_call` are not what the workflow's `manual` step declares; the message names the wrong or missing ones and the allowed ones (400; issue 6774) |
| `SND-GRAPH-149` | A `workflow_call` found its `one-per-workflow` workflow busy; nothing was started and the same `requestId` may try again (409; issue 6774) |

### Workflow errors (`WorkflowErrors`)

The workflow engine's catalogue (engine spec §8) is a second class, `Aw.Sindri.Core.Workflow.WorkflowErrors`, validated
together with `SindriErrors`. Retired codes stay reserved in `WorkflowErrors.Retired` and are never reused.

| Code | Kind | When |
|---|---|---|
| `SND-SETUP-007` | conflict | The approve-all plan or its challenge is asked for before a profile is approved |
| `SND-FORGE-001` | conflict | A pull-request call while the live profile names no forge (`workflow.forge.adapter`) |
| `SND-FORGE-002` | forbidden | The forge port refused the call: a host outside `workflow.forge.hosts`, a missing or rejected credential, input it doesn't accept |
| `SND-FORGE-003` | notFound | The forge has no such pull request |
| `SND-FORGE-004` | unavailable | The forge can't be reached, is rate limiting, or a push failed |
| `SND-FORGE-005` | forbidden | The forge refused this request for one repo (an HTTP 403 that is not a rate limit); the credential is fine, and a list read skips that repo's PRs and goes on |
| `SND-FORGE-006` | forbidden | The forge answered that the repo's organization has not authorized this token for SAML SSO (`AW-FORGE-010`); the token is good, a list read skips that repo's PRs and goes on, and the PR page names the fix |
| `SND-WF-001` | notFound | No such instance (`sindri workflow list`) |
| `SND-WF-002` | none | Retired (engine spec rev 8): Updates serialize per workflow, so there is no version conflict |
| `SND-WF-003` | conflict | The trigger isn't allowed here (`allowedCommands` in `status`) |
| `SND-WF-004` | conflict | A gate refused; act on the reasons |
| `SND-WF-005` | conflict | A stale run token; use the token in `status` |
| `SND-WF-006` | invalid | An ambiguous address; use a listed address |
| `SND-WF-007` | none | Retired: authorization is the API's `SND-AUTH-002` |
| `SND-WF-008` | invalid | A malformed desk report |
| `SND-WF-009` | conflict | The command's nonce was used, expired or is for another version |
| `SND-WF-010` | unavailable | No runtime for a named block or resource in this build |
| `SND-WF-011` | forbidden | The effect kind isn't on the profile's effect allowlist (`workflow.effects`) |
| `SND-WF-012` | conflict | An earlier attempt of this item is still live |
| `SND-WF-013` | conflict | A workflow challenge expired, or its subject changed |
| `SND-WF-014` | invalid | `--item` and `fact:item`'s `id` differ |
| `SND-WF-015` | unavailable | An effect couldn't be sent: its block replied an undeclared outcome, or every retry failed; the instance parks (dispatch) |
| `SND-WF-016` | unavailable | A Step input has a descriptor but no runtime in this build; refused at `recipe approve` and at `workflow start`; if the runtime is gone after approval, the Step's `FillInput` parks the instance (`SND-WF-010`, the question names 016) and a restart tries again |
| `SND-WF-017` | conflict | The text a pull refilled differs from what the run recorded; nothing is served (re-run the Step) |
| `SND-WF-018` | conflict | A Step input, re-run on a cache miss, differs from what the run recorded; the Step does not run on different data (re-run the Step) |
| `SND-WF-019` | invalid | A Step input filled an invalid plan: a bad section name, a section over 256 KiB, a typed result over 256 KiB, or a plan over 1 MiB; the Step fails |
| `SND-WF-020` | unavailable | A Step input's fill timed out: it ran past 30 minutes, or sent no heartbeat for 2 minutes; the Step fails with the code and the seconds |
| `SND-WF-021` | not found | A Step input's `{ profile: key }` argument names a key no input can read; the fill fails and the Step with it (an unset key is the open window; no profile is `SND-PROFILE-001`, an unavailable section) |

