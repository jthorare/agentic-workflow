---
aw-doc: 1
id: pr-readiness-design
kind: spec
title: "PR readiness, self-evolution and production verification"
status: draft
repos: [jthorare/agentic-workflow]
issues: [5222]
---

# PR readiness, self-evolution and production verification

Status: draft, revision 7 (skills lane, 2026-12-17). Serves issue 5222, the owner's approved intent: seven initiatives and 17 proposed PRs. This spec does not repeat the issue. It says what the issue leaves open, what it gets wrong against the code, and how the work is cut into PRs.

Code facts were read at `origin/main` `adcbcb8c71` and rechecked for revision 5 at `3a45869f45`. Two changes matter that the issue could not see. PR 5179 merged after the issue's author wrote it and added the review proof gates. PR 5209 (the board pipeline templates) merged on 2026-12-17, through PR 5272. Its templates and the `board_card` block are on main. It also added `skills/_shared/review-prevention.md`, which PR 5361 moved into `skills/_shared/review-proof-gates.md`.

Reviews before ready: three `/autoplan` rounds, then meta's UX pass on §6. No owner read (owner decision, 2026-11-11, spec PRs). Revisions 2, 3 and 4 answer the three rounds in order. Revision 5 answers the first review of this PR, with its nits and meta's UX points. Revisions 6 and 7 answer the second and the third review. Revisions 5 to 7 also compare the spec with the outside session's eight draft PRs and its branch for position 02, at their heads of 2026-12-17 (§7, §8).

## 0. The one question

Every agent on every provider asks the same thing before it touches a PR's draft flag: **may I ask a person to review this revision?**

Today four places answer it, each with its own rules:

| Place | What it does today | Evidence |
|---|---|---|
| `shipRelease` | Opens a ready PR. It opens a draft only for a user-facing diff with a missing or failed verification pack | `skills/shipRelease/SKILL.md:150-152` |
| `prChampion` | With `--ready` it runs `gh pr ready` in Step 2, before it reads any gate. `shipRelease` passes `--ready` unless it opened the PR as a draft | `skills/prChampion/SKILL.md:85`, `skills/shipRelease/SKILL.md:156`, `:158` |
| `specToProvenPR` | Opens a draft in step 7. After its review, step 9 runs `prChampion` with `--ready` by itself, then stops for the human before the merge | `skills/specToProvenPR/SKILL.md:109`, `:123` |
| Sindri's Reviews list | Shows CI and "Required checks" per head from the profile's review block. It never says ready | `src/Sindri/Aw.Sindri.Features/ListReviews/ReviewSummaryReader.cs:12-16` |

A fifth place answers a different question. `aw-meta merge-check` decides "may this merge" from required checks, `APPROVED` and `CLEAN` (`src/Meta/Aw.Meta.Core/Gate/CiGate.cs:15-28`). This spec does not change it.

The worked example from the issue, in this spec's terms. A reviewer session checks commit A. The author pushes B. Six checks pass on B. The review receipt, the Bugbot review and the proof bundle still name A. The decision is `hold` with three reasons. The PR stays a draft. Reviews shows who acts on each reason.

A recheck reads GitHub again. If C arrives while the read pages, Sindri discards the read and writes nothing.

## 1. Goals

- **REQ-1** One read-only command returns the same readiness decision to Claude Code, Codex, Cursor and Antigravity for the same inputs.
- **REQ-2** A read that is incomplete, or that raced a push, never becomes a decision. Unknown holds.
- **REQ-3** A decision names the exact revision: host, repository id, PR, base tip, merge base, head, diff digest, scope digest and policy revision.
- **REQ-4** The decision needs a review receipt from a fresh session in a separate worktree. A self-review, an unverifiable reviewer or a receipt for another diff holds.
- **REQ-5** Bugbot clears the gate only with an explicit clean review, from the expected account, on the head commit.
- **REQ-6** Every hold has a reason, a source, an owner and a next action a machine can branch on.
- **REQ-7** Every accepted requirement of the frozen brief has an owner and proof for the tested revision, or a deferral a person approved.
- **REQ-8** One writer records decisions per repository and PR. A stale worker cannot write.
- **REQ-9** Confirmed corrections become private proposals with a reproducer, a cost and a retirement condition. Only the owner promotes one.
- **REQ-10** A board card resumes intake, delivery and PR review once, and shows one current decision.
- **REQ-11** A project closes on the deployed behavior, read with an authorized read-only probe, not on the merge.
- **REQ-12** Nothing here merges, deploys, installs a rule or rotates a provider. The first phases only observe.

Not goals: replacing `aw-meta merge-check`, a GitHub webhook receiver, a second Needs You queue (§5), a second card identity (§5).

## 2. Where the issue and the code disagree

Nearly every `path:line` in the issue still points at the right code. Since the issue's revision `f1b826c692`, only two of its cited areas changed: the review skills (PR 5179) and `Boards/DefaultBoard.cs`. The disagreements are about what the code does, not where it is.

### 2.1 Forge reads

| # | Issue says | Code on main | Consequence for the spec |
|---|---|---|---|
| F1 | The thread query reads 100 flags once, so readiness can miss threads | True, in two places with opposite errors. Forge reads every root comment over REST, and a thread past the first 100 flags defaults to unresolved (`GitHubForge.Threads.cs:12`, `:222`). That is a false hold. `prChampion` reads only `reviewThreads(first:100)` (`SKILL.md:104`), so it never sees an open thread at position 130. That is the unsafe pass | Ph1a fixes the display read. Ph1b reads every page for the decision. Ph4b stops using the skill's own query in an `enforce` repository |
| F2 | "Never forward credentials to a continuation on another host" | Forge already never follows an off-host link (`GitHubApi.cs:62`, `:109-110`). It stops and returns the short list as a success. Page 20 does the same (`:48`) | The bug is silent truncation, not a leaked token. Ph1a turns both into a typed failure |
| F3 | Read checks and statuses at the pinned head | Check runs stop at 50 pages and drop the `More` flag (`GitHubForge.cs:146`, `:166-172`). A 404 on statuses reads as "no statuses" (`:178-181`). Zero runs is `ChecksState.None`, the same value for "none exist" and "none read" | Ph1a keeps `More`, and Ph1b separates empty from unread |
| F4 | Read required contexts from base policy, rulesets included | Nothing in `src/Forge` reads branch protection or rulesets. Three other "required" notions exist: the profile's review block (`Aw.Sindri.Core/Reviews/RequiredChecks.cs`), `gh pr checks --required` in aw-meta (`Aw.Meta.Core/Github/RequiredCheck.cs`) and the same call in `prChampion`, where a failure becomes `[]` (`SKILL.md:102`) | Ph1b adds the first real read. §3.1 gives GitHub's set its own name. Open decision 4 |
| F5 | Record the immutable repository id, merge base, actor id and verified App identity | `ForgeRef` is host, owner, repo and number. `PullSnapshot` has base ref and tip and the head, no merge base and no repository id. `CheckRun.App` is the app's slug. `ForgeThread` has `Author` (a login) and `IsBot`, and no commit for a review | All of these are new fields in Ph1b. None is a rename |
| F6 | The collector samples the target before and after paging | No read does this today. `ForgePullRequests.Get` calls `GetPull` then `ListThreads` and joins them (`ForgePullRequests.cs:29-43`) | As the issue says. The display path stays as it is |

### 2.2 Skills and review receipts

| # | Issue says | Code on main | Consequence |
|---|---|---|---|
| S1 | `prChampion` uses saved success shortcuts | True. `initial_review: done` in its state file skips the review for every later head (`SKILL.md:72`) | Ph4b keys the skip on the receipt, not on a flag |
| S2 | PR 3 records an independent reviewer session in `prepare-diff.sh` | `prepare-diff.sh:39` already computes the base tip and line 118 does not print it. No file records a session. The review state file has `last_reviewed_sha`, `reviewed_diff_id` and `reviewed_at` (`skills/_shared/review-file.md:31-37`) | The receipt is new. Its facts mostly exist. §3.3 |
| S3 | The diff digest identifies the diff | `diff_id` is the `git patch-id` of the filtered diff: lockfiles, snapshots and generated files are left out (`prepare-diff.sh:42-48`, `:72`). A lockfile-only push keeps the same id. `git patch-id` also ignores whitespace | The decision key needs an exact digest of the whole diff. The receipt keeps both. §3.2 |
| S4 | PRs 5 and 6 add owner search, duplicate scan and regression checks | PR 5179 landed the rules: `skills/_shared/review-proof-gates.md` (proof, regression, sprawl, performance), the lens `proof-and-performance.md`, a stricter duplication lens and an `evidence` field per finding. PR 5361 moved the overlapping table of `skills/_shared/review-prevention.md` (from PR 5209) into it and deleted that file | Ph5 and Ph6 shrink to what is still open. §7. One shared file holds the rules |
| S5 | Run the duplicate query for every logic change | `dup-index.sh` runs only when the review selects the duplication lens (`skills/review/SKILL.md:210-211`). Exit 3, exit 2 and a timeout all become `unavailable`, and the lens brief says not to mention the index | As the issue says. The unknown must reach the receipt |
| S6 | The evidence selector can accept stale evidence | True. A pack whose record names the PR number matches whatever head it ran on (`evidence-select.sh:105-108`) | As the issue says, in Ph6 |
| S7 | `addressReview/SKILL.md:279-310` | The file moved twice since. The replies are its Step 9, "Reply and resolve on GitHub". The state file is its Step 10, "Update the state file and the learnings" | Cite the step names |
| S8 | A `reviewBots` key names the bots | It holds logins (`skills/prChampion/SKILL.md:64`). No `skills/_shared/repo-config.sh` exists, so the skill falls back to `jq`. No schema covers `repo.json`: `schemas/repo-config/` holds `commands.schema.json` only | §3.6 gives the `readiness` block a schema and an account id |

### 2.3 Packets, proposals and templates

| # | Issue says | Code on main | Consequence |
|---|---|---|---|
| P1 | Add stable requirement ids to the scope payload | `acceptance.json` items already have an id and a text that never change, a `supersededBy` and evidence with a commit (`Kinds/Line/AcceptanceItem.cs`, `EvidenceRef.cs`) | The brief gets requirement ids of its own (`REQ-1`) in a new `scope.json`, as draft PR 5294 builds it. Ph8 ties each acceptance item to the requirement it proves |
| P2 | Extend `ScopingChecks` | The scoping kind is fifteen fixed files. `aw-packets` checks `brief.md`, `sources.json` and `acceptance.json` for shape only (`docs/csharp/packets.md:130-145`). The code comment sends their meaning to Sindri's `ScopePacketChecks`. No class of that name is under `src/Sindri` | Ph7 adds an optional typed `scope.json` and leaves `sources.json` alone, so an old packet keeps its hash. Not verified: where the meaning checks went |
| P3 | Amendments | Only a phase packet has them, and they grant paths (`PhaseAmends.cs`) | A brief amendment is new |
| P4 | "Requires an approved Linear export" | A search of `Aw.Sindri.Core` finds no milestone or project-document read | A real prerequisite. Open decision 6 |
| P5 | Keep receipts outside the candidate branch | A `review` packet kind exists, with `review.json` checked for shape only, frozen under `$AW_STATE_DIR/packets/<owner>/<name>/<id>/frozen/` (`PacketKinds.cs:100`) | The receipt is a frozen `review` packet. No new store |
| P6 | Deduplicate in the existing proposal store | True as described: target plus normalized title, rejected ones never saved again (`SqliteProposalStore.Save.cs:24-36`) | Reuse as is |
| P7 | The miner consumes corrections | Two miners exist: the `steering-miner` graph and the `aw-evolution.py` worker that `EvolutionService` starts (`EvolutionService.cs:50-66`) | Ph9 adds one ingest pass that `EvolutionService.Run` calls. It saves through the same proposal store. It adds no third miner |
| P8 | Add Codex, Cursor and Antigravity adapters to `skill-evals.sh` | The script runs `claude plugin eval` only. It has a $60 daily cap. Ten cases are 240 runs | Feasibility and cost are unknown. Open decision 7 |
| P9 | Reuse the board templates | Main's three templates (`board-project-stage`, `board-plan-build`, `board-pr-follow-up`, `Graph/Templates/BoardPipeline.cs`) start by hand, work locally and say "Never publish, push, merge ... or mark a PR ready". None opens a draft | Draft creation in Ph13 is a new external write. Open decision 5 |
| P10 | Sample the ledger head, wait, then read the card | Main's `board_card` block (`Graph/Blocks/BoardCardBlock.cs`) does this: a check, then an act. It can still miss a pause that lands between the two | Ph14 reuses the block for the read. The fence is the ledger's order (§3.5) |
| P11 | A session reply or a timeout never clears a hold | `ask_owner` accepts an answer from `session:...` and answers with its default on timeout (`AskOwnerBlock.cs:8-9`). One board template asks, `board-plan-build`. It guards the answer with a code node on `decision.answeredBy` (`BoardPipeline.cs:43`, `:45`). The other two have no `ask_owner` node | The decision service applies the same rule itself. It does not trust the graph |
| P12 | A push schedules the read | Sindri has no webhook. A poll exists: `ForgePullRequests.Changes` calls `IForge.GetPullDigest` in batches (`ForgePullRequests.Changes.cs:56`). `PullDigest.Version` is `updated_at`, head, the summed check state and the comment count. It has no base tip and no `mergeable` | Ph2b reuses that loop with a digest of its own. §3.5 |
| P13 | New tables | The ledger is at migration 0025 and views at 0018. The boards spec reserves ledger 0026 and 0027 and views 0019 | One new views table (§3). Take the next free number at merge |
| P14 | A card's hands-off flag stops the handoff | The event `board.card.flags.set` exists (`Events/BoardCardFlagsSet.cs`) and the projection reads it. No feature writes it yet | Ph14 needs the boards PR that writes it |

## 3. Shared contracts

Five records. Each has one writer. All five are data, never instructions: Sindri treats any text inside them as untrusted.

| Record | Writer | Stored | Goes stale when |
|---|---|---|---|
| Observation | the Forge collector | not stored whole. Its digest and counts ride in the decision | the poll digest changes. Always before a write |
| Review receipt | `/review`, through `aw-packets freeze --kind review` | `$AW_STATE_DIR/packets/<owner>/<name>/<id>/frozen/` | the whole-diff digest changes |
| Proof bundle | the proof skills, through `aw-packets freeze --kind proof` | the same folder | the whole-diff digest changes, a file's hash differs, or the scope digest changes |
| Readiness decision | `GetReviewReadinessService`, the only one | the ledger event `review.readiness.decided`, and a views row per PR | any key field or input digest changes, or a newer slot exists |
| Slot (the generation) | the same service | the idempotency key of each `review.readiness.*` event | a higher slot exists for the repository id and PR |

**Storage.** What is new, what was considered, and why:

| New | Existing home considered | Outcome |
|---|---|---|
| Two ledger events, `review.readiness.requested` and `.decided` | the `events` table | No new ledger table. The key chain of §3.5 is the fence |
| One ledger event, `review.approval.recorded` | the `events` table | No new table |
| `view_review_readiness`, one row per PR | the per-head `ReviewSummary` files (`FileReviewSummaries`) | New views table. The summary store is keyed by head and has several writers. The decision is keyed by PR, has one writer, and `views rebuild` must be able to replay it |
| ETags and the last digest per PR | none | Memory only. A restart reads every PR once, compares each digest with the one in its newest `decided`, and queues a run on a difference |
| Rate-limit wait: when a readiness request may be sent again, and failures in a row (Ph2) | `poll_cursor` (ledger 0013, `IPollCursors`) | Reused, no migration. One row per (GitHub connection, event kind `review.readiness.poll`) with a null `cursor`. Written through `IPollCursors.Save` after a 403 or 429, or when the hour's budget is spent (`backoff_until` is the reset time). The wait is `PollBackoff.Next`. A restart reads the row before its first poll. The key has no PR on purpose: the limit belongs to the token |
| The mode record: each repository's mode at Sindri's last read of the base tip | the views row | New file, `$AW_SINDRI_HOME/readiness/modes.json` (Ph2). The CLI must read it with serve down, and it can't open `views.db` then (§3.2). Written by rename, so a reader never sees half a file |
| Tries in a row per PR | none | The `try` number in the payload of the newest `requested` (§3.5) |
| Receipt and proof bundle | the packet store | Existing `review` and `proof` kinds |
| Author sessions per branch | `$AW_DIR/reviews/` | One JSON-lines file per branch |
| Correction outcomes (Ph9) | the review state file | A field per finding in `$AW_DIR/reviews/<n>.json`. No table |
| Rollout state of a proposal (Ph12) | the `proposals` table (ledger 0024) | One nullable JSON column there. `ProposalState` stays as it is |
| Audit result (Ph15), production observation (Ph17) | the `events` table | Ledger events. The project row gains one column. Unverified: which views table holds the project row (§11). Ph15 names it before it adds the column |

### 3.1 The observation

`PullObservation` is what one complete read of GitHub saw.

```text
target       host, repositoryId (GitHub's numeric id), number, baseRef, baseTip, head
state        open | closed | merged, draft, mergeable: yes | no | computing
checks       every run and status on head: name, appId, appSlug, conclusion, completedAt
required     known | unknown, and the contexts with the app each is bound to
threads      total, unresolved, each unresolved root id; pagesRead, complete
reviews      id, state, commit, authorId, authorType, submittedAt, editedAt, editorId, bodyDigest
comments     id, authorId, authorType, createdAt, editedAt, editorId, bodyDigest
completion   complete | incomplete(gaps[]: kind, list, detail) | moved
observedAt, retryAfter, digest
```

Rules:

1. The collector reads the poll digest (§3.5), reads every page, then reads the poll digest again. Any difference makes the observation `moved`. Sindri uses nothing from it. The second look compares the threads, the reviews, the comments, the checks and `mergeable`, and not only the head and the base tip. A second look that can't be read makes it `incomplete` (open decision 19).
2. Any gap makes it `incomplete`. A gap has a kind and names its list. The kinds are the 15 of `ObservationGapKind` in draft PR 5321. They include a list longer than 30 pages, a repeated cursor, a malformed list, a next link to another host, repository or list, and a GraphQL answer with `errors`. They also include a count that differs from GitHub's own total, and one id that came back twice with different content.
3. Empty is a claim. `threads.total = 0` is valid only with `complete`. A 404 on statuses is "no statuses" only as the answer to the first page. On a later page it is a gap.
4. `required` is GitHub's set, and this spec calls it **GitHub-required checks**. It needs two reads, as draft PR 5321 does them: the branch protection inside the base branch's own answer, and the rulesets from `/rules/branches/<branch>`. Both list a context that never reported. `known` needs both reads complete. A 403 or a 404 on either is `unknown`, never "no rules". When every gap of an observation has the source `policy`, the rest of it still counts: the decision holds with `checks.required.unknown`, not with `observation.incomplete`. The policy's `requiredContexts` list (§3.6) adds contexts to the set and never makes an unread set `known`. The profile's review block keeps its name, "Required checks".
5. The collector matches an author by `authorId`, GitHub's numeric account id. A login, a display name and a green check from an app with the same name do not match.
6. Bodies stay local. The observation carries their sha256 and, for a body that matched a clean format, that format's id.
7. Every sha in a record is 40 characters. A short one is a schema failure.

The collector is read-only by construction, not by promise. It depends on a new port, `IForgeReads`, which holds `Observe` and the poll digest and nothing else. An `Aw.Architecture.Tests` rule fails the build when a type under the readiness namespaces names `IForge`. Ph1b documents the least token scope the reads need.

The digest is the sha256 of the canonical JSON without `observedAt` and `retryAfter`.

### 3.2 The readiness decision

**The key**, in this order: `host`, `repositoryId`, `number`, `baseRef`, `baseTip`, `mergeBase`, `head`, `diffDigest`, `scopeDigest`, `policyRevision`.

- `diffDigest` is the sha256 of the output of `git diff-tree -r --raw --full-index --no-renames <mergeBase> <head>`. It covers each path, both modes and both blob ids. A re-indent, a lockfile change and a mode change each change it. A rebase that leaves the touched files alone keeps it. The review skill's `diff_id` is a second field, `reviewableDiffId`, and nothing gates on it.
- Sindri fetches the two commits into refs of its own, `refs/sindri/readiness/<number>/base` and `/head`, in the profile's checkout. It never moves a branch or `FETCH_HEAD`. The fetch takes no tags and no submodules. Every git call passes `--no-ext-diff --no-textconv`. A failed fetch or a missing checkout is the reason `diff.unknown`.
- `scopeDigest` is the effective digest of the frozen brief (§3.4), or `none`.
- `policyRevision` is the sha256 of the effective policy (§3.6), read at `baseTip`.

No caller knows the key. A caller sends host, owner, repository and number. The coordinator resolves the key.

**The decision:**

```json
{
  "apiVersion": 1,
  "mode": "observe",
  "key": { "host": "github.com", "repositoryId": 911, "number": 5240, "baseRef": "main",
           "baseTip": "46b9eed53d43f293be9fccf81860adc2087b45e3",
           "mergeBase": "0e499b03c1d2e4f5a6b7c8d9e0f1a2b3c4d5e6f7",
           "head": "b7c8d9e0f1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6",
           "diffDigest": "sha256:3f1c2a9d5e7b8c6f4a1d0e9b8c7f6a5d4e3b2c1a0f9e8d7c6b5a4f3e2d1c0b9a",
           "scopeDigest": "none", "policyRevision": "sha256:9ad2…" },
  "slot": 14,
  "verdict": "hold",
  "current": true,
  "checkedHead": "b7c8d9e…",
  "liveHead": "b7c8d9e…",
  "reasons": [
    { "code": "bot.stale", "kind": "failed", "owner": "bot",
      "source": { "kind": "review", "id": 2291, "commit": "a1b2c3d…" },
      "action": { "wait": "PT60S" }, "retryAfter": "2026-12-17T22:03:11Z",
      "next": "Wait for Bugbot on b7c8d9e" },
    { "code": "review.stale", "kind": "failed", "owner": "agent",
      "source": { "kind": "receipt", "id": "review-5240-2aa0c1d3e4f5" },
      "action": { "skill": "review" },
      "next": "Run /review on b7c8d9e in a fresh session" }
  ],
  "passed": ["checks.required", "threads", "mergeable"],
  "notes": ["brief.none"],
  "inputs": { "observation": "sha256:…", "receiptId": "review-5240-2aa0c1d3e4f5",
              "receipt": "sha256:…", "proof": null, "policy": "sha256:9ad2…" },
  "requestedBy": "session:launch:8841",
  "decidedAt": "2026-12-17T22:02:11Z"
}
```

- `verdict` is `ready` or `hold`. No third value exists (issue 5222: unknown means hold). With `mode: off` the answer has no `verdict` at all.
- `kind` is `failed` (Sindri read the fact and it is bad) or `unknown` (Sindri could not read it). No other value exists.
- `owner` is one of six tokens: `owner` (the person), `agent`, `bot`, `ci`, `sindri`, `anyone`. No other value exists. The app writes them as "You", "An agent", "Bugbot", "CI", "Sindri (automatic)" and "Anyone".
- `notes` holds codes only, from this list: `policy.pending` (the block in this PR takes effect after it merges), `brief.none` (no brief: proof not checked), `bot.none` (no bot named), `regression.none` (no regression commands named), and for the policy query `sync.none`, `connection.none`, `connection.signin` and `observation.pending` (§3.2, the policy query's table). A skill never branches on a sentence.
- `current` is false when the live key or an input digest differs from the decision's. A skill never acts on `current: false`.
- A stored `ready` that is not current is never returned as ready. The answer is a hold with `observation.moved`, `current: false` and exit 1. In the example the other values are cut with `…` to fit the page. A real answer and a fixture carry every value in full (§3.1 rule 7).
- Reasons sort by `code`, then by `source`. The `passed` words are `checks.required`, `threads`, `mergeable`, `bot`, `review`, `duplicates`, `boundary`, `regression`, `proof`, `scope`. A gate that did not apply gives no word.
- A skill branches on `code`, `kind`, `owner` and `action` only. `next` is a sentence built from a fixed template per code. A slot in it takes a number, a sha, a time, or an id that matches `[A-Za-z0-9._-]{1,64}`. `source` holds the same four kinds only. A branch name, a key path and an id that fails the pattern go in `detail`.
- `<cause>` is a fixed phrase per cause, never GitHub's text. `source.id` of `observation.incomplete` and `observation.stopped` holds the cause and the list, such as `PageLimit.comments`. The cause is a gap kind (§3.1 rule 2), `TimedOut` or `Restarted`. The phrases are "GitHub didn't answer" (`Unavailable`), "the comment list is longer than 30 pages" (`PageLimit`, with the list's name), "the read took over 120 s", "Sindri restarted during the read", and "GitHub's answer for the comment list was not complete" for any other kind.
- Any string GitHub or Linear wrote (a check name, a login, a path, a title) sits in a `detail` field. For a `proof.*` or `scope.*` reason, `detail` also holds the requirement's own words from the brief, and `next` keeps the id only. For a session caller the endpoint fences `detail` through `IReviewFencing`, as the other review reads do. Ph2 has a fixture whose check name is an instruction.

**The reason table.** One row per code. This is the one copy: the JSON, the CLI text and the app all read it.

| Code | `kind` | `owner` | `action` | What the app shows | `next` |
|---|---|---|---|---|---|
| `decision.none` | `unknown` | `anyone` | `run: recheck` | Not checked yet | Run a check |
| `observation.pending` | `unknown` | `sindri` | `wait` | Still checking | Wait until `<time>` |
| `observation.incomplete` | `unknown` | `sindri` | `wait` | Couldn't read all of the PR from GitHub | Sindri tries again at `<time>` |
| `observation.stopped` | `unknown` | `owner` | `run: recheck` | Stopped after 3 tries: `<cause>` | Recheck to try again |
| `observation.moved` | `unknown` | `anyone` | `run: recheck` | The PR changed since the check | Run with `--recheck`. After one recheck that returns this code again, stop and report the race |
| `sindri.unavailable` | `unknown` | `owner` | `run: sindri serve` | Sindri isn't running | Run `sindri serve` |
| `diff.unknown` | `unknown` | `owner` | `ask` | Couldn't fetch the PR's commits into the checkout | Check the repository's checkout in Settings |
| `checks.red` | `failed` | `agent` | `skill: prChampion` | `<n>` checks failed | Fix the failing checks |
| `checks.pending` | `failed` | `ci` | `wait` | `<n>` checks still run | Wait for CI |
| `checks.required.missing` | `failed` | `ci` | `wait` | A GitHub-required check has no run on this commit | Wait for the run, or rerun it. When no workflow reports it any more, ask the owner to drop it from the branch rules or from `requiredContexts` |
| `checks.required.unknown` | `unknown` | `owner` | `ask` | Couldn't read which checks GitHub requires | Give the GitHub connection read access to the branch rules |
| `conflict` | `failed` | `agent` | `skill: prChampion` | Conflicts with the base branch | Merge the base branch into the branch |
| `mergeable.unknown` | `unknown` | `sindri` | `wait` | GitHub is still working out whether it merges | Sindri is checking again |
| `threads.open` | `failed` | `agent` | `skill: addressReview` | `<n>` review threads are open | Answer or fix each thread |
| `bot.missing` | `failed` | `bot` | `wait` | Bugbot hasn't reviewed this commit | Wait for Bugbot |
| `bot.stale` | `failed` | `bot` | `wait` | Bugbot's last clean review is on an older commit | Wait for Bugbot on `<head>` |
| `bot.adverse` | `failed` | `agent` | `skill: addressReview` | Bugbot found something on this commit | Fix Bugbot's findings and push. A reply alone does not clear it. When every finding is wrong, reply on each and ask the owner to request a new Bugbot review |
| `bot.unverified` | `failed` | `owner` | `ask` | A clean Bugbot review didn't come from the account in the policy, or someone edited it | Check the review's author on GitHub. A wrong account in the policy: fix the block on the base branch. An edited review or another account: ask Bugbot for a new review |
| `review.missing` | `failed` | `agent` | `skill: review` | No independent review of this diff | Run `/review` in a fresh session |
| `review.stale` | `failed` | `agent` | `skill: review` | The independent review is for an older diff | Run `/review` on `<head>` in a fresh session |
| `review.self` | `failed` | `agent` | `skill: review` | The review came from a session that wrote the code | Run `/review` in a different session and worktree |
| `review.unverified` | `unknown` | `agent` | `skill: review` | Can't tell who reviewed: the receipt holds no session id | Run `/review` again in a session that reports its id |
| `review.author.unknown` | `unknown` | `owner` | `ask` | Can't tell who wrote the code: the branch has no record of its first author | Ask the owner to confirm the author. Another `/review` can't make the record |
| `review.open` | `failed` | `agent` | `skill: addressReview` | `<n>` blocking findings are open | Fix each finding and rerun its failing case, or reject it with a reason. Then run `/review` again |
| `review.recurring` | `failed` | `owner` | `ask` | A finding came back after two fixes | Fix it by hand, or have an agent reject it with your reason. Then run `/review` again |
| `duplicates.unknown` | `unknown` | `owner` | `ask` | The duplicate scan could not run: the repository has no code index | Run `sindri repo onboard <path>`, then run `/review` again. Or set `duplicates.notIndexed: pass` on the base branch |
| `duplicates.stale` | `unknown` | `owner` | `ask` | The duplicate scan read a code index older than this PR's merge base | Pull the default branch in the repository's checkout, then run `sindri services run code-index-main-move` (the service also runs by itself every minute). When `sindri code-index status` shows the new commit, run `/review` again |
| `duplicates.uncovered` | `unknown` | `agent` | `skill: review` | The duplicate scan checked 0 symbols while source lines changed | Run `/review` again. Its duplication lens searches for an existing owner by hand and records the search |
| `duplicates.failed` | `unknown` | `agent` | `skill: review` | The duplicate scan failed, timed out or did not run | Run `/review` again |
| `boundary.failed` | `failed` | `agent` | `skill: prChampion` | The dependency check failed | Fix the edges the check names |
| `boundary.unknown` | `unknown` | `owner` | `ask` | The dependency check could not run | Run the repository's `boundaryCommand` by hand and fix what stops it. Then run `/review` again |
| `regression.failed` | `failed` | `agent` | `skill: prChampion` | Regression suite `<suite>` failed | Fix what `<suite>` found and run it on `<head>`. Then run `/review` again |
| `regression.missing` | `failed` | `agent` | `skill: prChampion` | Regression suite `<suite>` has not run on this commit | Run `<suite>` on `<head>`. Then run `/review` again |
| `regression.unknown` | `unknown` | `agent` | `skill: prChampion` | Couldn't read the result of regression suite `<suite>` | Run `<suite>` on `<head>`. Then run `/review` again |
| `proof.missing` | `failed` | `agent` | `skill: specToProvenPR` | No proof for `<item>` | Produce the evidence for `<item>` |
| `proof.stale` | `failed` | `agent` | `skill: specToProvenPR` | Proof for `<item>` ran on an older diff | Re-run the evidence for `<item>` |
| `proof.inaccessible` | `failed` | `agent` | `skill: ui-evidence` | A reviewer can't open the evidence for `<item>` | Publish the artifact where the reviewer can read it. Then freeze the proof again |
| `proof.unsupported` | `unknown` | `owner` | `ask` | The proof packet is a version this build can't read | Reinstall Sindri (`scripts/install-cs.sh`) |
| `scope.missing` | `failed` | `owner` | `ask` | The policy needs a frozen brief and none exists | Freeze the brief with `aw-packets freeze --kind scoping <packet-dir>`, or set `brief: optional` on the base branch |
| `scope.changed` | `failed` | `owner` | `ask` | The source changed after the freeze: `<n>` items | Ask the owner to keep the frozen brief or to ask for an amendment |
| `scope.unapproved` | `failed` | `owner` | `ask` | A change to the brief waits for approval: `<n>` items | Ask the owner to approve the amendment, the deferral or the sibling PR named in `detail` |
| `policy.unknown` | `unknown` | `owner` | `ask` | The `readiness` block has a key or value this build can't read | Fix the block on the base branch. The key path is in `detail` |
| `policy.changed` | `failed` | `owner` | `ask` | This PR edits the `readiness` block | Ask the owner to approve the change in Sindri |
| `card.paused` | `failed` | `owner` | `ask` | You paused the card | Turn Hands-off off on the card. Main has no such switch yet: it comes with the boards PR that writes `board.card.flags.set`, which Ph14 waits for |
| `card.unknown` | `unknown` | `sindri` | `wait` | Couldn't read the card: the views are behind | Sindri is checking again |
| `tool.error` | `unknown` | `owner` | `ask` | The command failed | See the `SND` code of the answer in `docs/sindri/errors.md` |

Dotted codes are decision reasons. `SND-REVIEW-0NN` codes are tool errors. Main ships 001 to 009, 404 and 503 (`SindriErrors.Review.cs`). Two specs reserve 010 to 024: the PR review page spec (2026-11-04, §9) has 010 to 014, and the Reviews page spec (2026-11-12, §9) has 015 to 024. So the next free number is 025. This spec numbers no new code. The branch for position 02 opened a family of its own, `SND-READY-001` to `004`, and a new tool error of this spec takes the next free number there (§7, Ph2). Two reserved codes already say what this spec needs, and it uses them as they are. `SND-REVIEW-020` is a bad PR link. `SND-REVIEW-023` is a CLI that can't reach Sindri. Ph2 lists both kinds in `docs/sindri/errors.md`.

**Every action can clear its code.** An action changes the fact the code reads, or it waits for something that does. A code that reads the receipt clears only with a new receipt, so its next step ends with `/review`, unless the fix changes the diff and the receipt goes stale by itself.

**Two texts for the owner's steps.** Six reasons have a step that only the owner can take: four approvals and two others. Their `next` in the table is written for an agent and says "ask the owner". An answer to a person has one more field on them, `nextOwner`:

| Code | `nextOwner` |
|---|---|
| `review.author.unknown` | Compare the reviewer's session with the authors of the commits, then approve |
| `scope.changed` | Read the changed source beside the frozen brief, then keep the brief or ask an agent for an amendment |
| `scope.unapproved` | Read what changes in the brief, then approve |
| `policy.changed` | Read the old and the new block, then approve |
| `bot.adverse` | Have an agent fix Bugbot's findings and push. When every finding is wrong, request a new Bugbot review on GitHub |
| `checks.required.missing` | Wait for the run, or rerun it on GitHub. When no workflow reports it any more, remove it from GitHub's branch rules, or from `requiredContexts` in `.agentic-workflow/repo.json` |

- **The app** shows `nextOwner` when a reason has one, and `next` for every other reason.
- **A session** gets `next` only: the routes and the MCP tool leave `nextOwner` out for a session caller. The CLI leaves it out too when the harness probe (below) finds an agent above it, since a lane session can read the person's token.
- **A person's terminal** prints `nextOwner`. With `--json` it has both fields.
- `next` is the same for every caller. Neither text ever prints the approve command.

The requirement ids in the `proof.*` rows fit the id pattern, or they go in `detail`.

**The Bugbot verdict** (`BugbotVerdict`) applies only when the policy names an account (§3.6). It is `clean` only for a review that nobody dismissed, whose `authorId` is the policy's id, whose `commit` is `head`, whose `editedAt` is null, and whose body matches one allowlisted clean format in full. The decision stores the matched format's id.

- An edited body is never clean. It is `bot.unverified`.
- Anything from the bot's account after its clean review that is not itself clean is `bot.adverse`. That includes a comment with no commit.
- A clean phrase inside a quote, silence, a green check and a resolved thread are never clean.

**The command.** The verb is singular, like the one existing review verb (`sindri review fix`):

```text
sindri review readiness <owner/name#N | link> [--recheck [--timeout D] [--detach]]
                        [--expect-head <sha>] [--json] [--fence | --no-fence]
sindri review policy <owner/name> [--file <repo.json> | --write | --diff <digest>] [--json]
                        # the effective policy at the base tip; --file checks a file; --write writes a starter block
                        # into repo.json on the current branch; --diff shows what a digest would change
sindri review approve <digest>      # a person's: records review.approval.recorded for a policy change, an amendment,
                                    # a deferral, a sibling PR, a kept brief or an author. Not a verdict on the PR
GET  /sindri/reviews/{owner}/{repo}/{number}/readiness               # a query
POST /sindri/reviews/{owner}/{repo}/{number}/readiness/recheck       # a job a session may request
GET  /sindri/reviews/{owner}/{repo}/policy[?diff=<digest>][&login=<login>]   # a query: the effective policy, the old and
                                                                     # new block of a digest, or a login's account id
POST /sindri/reviews/approvals  { digest }                           # a person's command, refused for an agent session
MCP  sindri_review_readiness { repo, number, recheck?, expectHead? }
exit 0 ready and current, or a policy query that names observe or enforce · 1 hold, off or not running · 2 a tool error
```

- The read never starts serve. Neither does `--recheck`. A session may call both.
- `--recheck` waits for a `decided` in any slot above its own `requested`. After a `moved` read that decision belongs to the reread. `--timeout` defaults to 120 s (agent default, the same as `setup --apply`). On timeout the answer is a hold with `observation.pending` and a `retryAfter`. `--detach` returns that answer at once.
- `--expect-head <sha>`: when the decision's head or the live head differs, the answer is a hold with `observation.moved` and `current: false`.
- **Approval is a person's act.** The main way is the app: the reason's row on the PR page has an Approve action (§6.5), and the app holds the token. `sindri review approve` is the second way. It refuses with `SND-AUTH-002` when Sindri launched the caller, and also when the harness probe finds an agent harness among the command's parent processes or agent variables. That probe exists: `Commands/Probe/HarnessProbe` reads up to 64 ancestors. Today the CLI calls as a person whenever it can read the per-start token (`CallerHeaders.ReadToken`), so a lane session would pass without this check.
- This stops an honest mistake: an agent short on proof that approves its own amendment. It does not stop an agent set on getting round it, and it is not meant to.
- **The approve route** is behind both ways: the app's Approve action and `sindri review approve` call `POST /sindri/reviews/approvals`. It refuses every caller but the person with `SND-AUTH-002`, through `OwnerCaller.Refusal`, as `RestartProcessService` does. The route sees only the token, so the harness probe runs in the CLI before the call. It refuses a digest that no current reason names, with a new code of the `SND-READY` family.
- **The policy route** answers `sindri review policy` and the old and new block that the app shows beside Approve. An agent session may call it. `--file` checks a file inside the CLI and calls no route. `--write` calls the route for the account ids only.
- `sindri review policy --diff <digest>` prints the old and the new block, so nobody approves a bare hash.
- `sindri review policy <owner/name> --json` answers the mode before a PR exists. With serve down it follows the two serve-down rows of the table below. With serve up it always tries to give a mode, as the next table says.
- `--write` creates `.agentic-workflow/repo.json` when the file is missing. It refuses when the file already holds a `readiness` block, names the block's path and points to `--file`. It warns when the current branch is the base branch. It runs with serve down: it resolves no account then and says so.

What the policy query answers about the mode with serve up (agent default):

| Case | Answer |
|---|---|
| Sindri syncs it and can read the base tip | the mode of the block at the base tip, exit 0. With no block: `off`, exit 1 |
| Sindri doesn't sync it (004), has no GitHub connection (008), or needs sign-in again (009). The mode record says `enforce`, however old the row is | that `SND-REVIEW` code, exit 2. A skill treats it as an error and opens a draft |
| The same three, and the record says `observe` | `observe`, exit 0 as after a good read, with a note that says why Sindri couldn't read the block |
| The same three, and the record says `off` or has no row | `off`, exit 1, with the same note |
| The same three, and the record can't be read, or it has no row while the views hold a decision for the repository | that `SND-REVIEW` code, exit 2. A lost row never hides a repository that was on |
| GitHub is connected, and the read of the base tip fails | the mode of the record's row, with the exit of a good read and the note `observation.pending`. With no row, or a record that can't be read: hold, `observation.pending`, exit 1 |

The bad case this stops: a repository on `enforce` drops out of `context.sources.github.repos`, and its gate turns off with no word to anyone. So Sindri keeps a repository's row when the repository leaves the sync list. The 24 h limit of the serve-down rule does not apply here: it never turns a recorded `enforce` or `observe` into `off`. The notes are `sync.none` (Sindri doesn't sync it), `connection.none` (no GitHub connection), `connection.signin` (sign in again) and `observation.pending` (GitHub is connected, but the read failed). The line on stderr says the same in words: "readiness is off for <repo>: Sindri doesn't sync it". For a recorded `observe` it says "readiness is on observe for <repo>, from the last good read: Sindri doesn't sync it". For `observation.pending` it names the recorded mode the same way, with the reason "couldn't read <repo> from GitHub".

To turn a repository off, the owner removes the block on the base branch while the repository is in the sync list. The next discovery read then writes `off`. For an `enforce` repository that left the list on purpose: add it to the list again, remove the block, and wait for one discovery read. Removing the block after it left the list changes nothing, since Sindri no longer reads it.

Only this answer changes. `--diff` and an account lookup still need the sync and the connection, and the readiness and recheck routes keep 004, 008 and 009.

No row means `off` here and a hold with serve down, for one reason. A running Sindri knows that it never read the repository. A CLI alone knows only that a file has no line.

Four cases stay where Sindri can't see the block and the answer is too mild. Each needs a missing prerequisite of §3.7 or a GitHub outage, and each ends with the next good read:

- The record says `observe`, Sindri can't read GitHub, and the block moves to `enforce`: the answer stays `observe`.
- The record says `off`, the GitHub sign-in expires, and the owner then merges an `enforce` block: the answer stays `off`.
- The owner merges the block in a repository Sindri never synced: `off`.
- Somebody turned the repository on from another box, and this box's Sindri never had a connection: `off`.

When it can't give a decision:

| Case | Exit | JSON on stdout | Line on stderr |
|---|---|---|---|
| No `readiness` block at the base tip | 1 | `{"apiVersion":1,"mode":"off"}` | `readiness is off for <repo>` |
| Head's block differs and base has none | 1 | the same, with `"notes":["policy.pending"]` | `readiness is off for <repo>. The block in this PR takes effect after it merges` |
| Serve is down, and the mode record says off with a `readAt` under 24 h old | 1 | `{"apiVersion":1,"mode":"off","readAt":"<time>"}` | `readiness is off for <repo> (Sindri's last read: <time>)` |
| Serve is down, and the record says on, has no row for the repository, has a row older than 24 h, or can't be read | 1 | hold, `sindri.unavailable` | `Sindri is not running. Run sindri serve.` |
| Never checked | 1 | hold, `decision.none` | `not checked yet. Run with --recheck` |
| The decision is not current, or `--expect-head` differs | 1 | hold, `observation.moved`, `current: false` | `the PR changed since the check. Run with --recheck` |
| Recheck timed out, or the request budget is spent | 1 | hold, `observation.pending` | `still checking. Try again at <time>` |
| The live head can't be read: a rate-limit wait, a spent budget or a GitHub error | 1 | hold, `observation.pending`, `current: false`, `retryAfter` from the `poll_cursor` row | `couldn't read the PR's head from GitHub. Try again at <time>` |
| Bad PR reference | 2 | hold, `tool.error`, `SND-REVIEW-020` | `Write the link as owner/repo#N` |
| Bad usage: an unknown flag or a bad value | 2 | hold, `tool.error`, `SND-CLI-003` | the usage line |
| Sindri doesn't sync the repository. The policy query: only as its table says | 2 | hold, `tool.error`, `SND-REVIEW-004` | `Sindri doesn't sync <repo>. Add it to context.sources.github.repos` |
| No GitHub connection. The policy query: only as its table says | 2 | hold, `tool.error`, `SND-REVIEW-008` | `Connect GitHub` |
| The GitHub connection needs sign-in again. The policy query: only as its table says | 2 | hold, `tool.error`, `SND-REVIEW-009` | `Sign in to GitHub again` |
| GitHub has no such PR | 2 | hold, `tool.error`, `SND-REVIEW-404` | `PR not found` |

**Who raises each code.** No guard sits on the prefix `/sindri/reviews/{owner}/{repo}/`: `EndpointTable.cs` has one group for queries and one for commands, and nothing per prefix. So the readiness service checks for itself, before it sends any request to GitHub for the PR. The recheck runs the same check. The policy query answers 004, 008 and 009 only in the cases of its table.

| Code | Raised when | What it reuses |
|---|---|---|
| `SND-REVIEW-004` | the repository is not in `IReviewRepos.Synced` | `SindriErrors.ReviewNotSynced`, as `FixTargets.cs:48-50` does |
| `SND-REVIEW-008`, `SND-REVIEW-009` | `ReviewConnectRules.For` answers a connect state | The rule and its two codes (`ReviewConnectRules.cs:35`, `:40`). On main they are only the Reviews list's connect state, and no route returns them as an error. The service turns them into `SindriErrors.ReviewNoConnection` and `ReviewSignInAgain` |
| `SND-REVIEW-404` | GitHub answers that the PR does not exist | `SindriErrors.ReviewPrNotFound`, as `GetReviewPageService.cs:73-74` does |

The service does not check `review.login` (007): a decision needs no login of the person.

`sindri review approve` with serve down records nothing. It exits 1 with `SND-REVIEW-023`, and it does not start serve.

**Serve down.** The CLI never reads the block from a checkout: a checkout can be parked on an old commit and would answer `off` for a repository that is on. Each time Sindri reads a base tip it writes that repository's mode to the mode record, `$AW_SINDRI_HOME/readiness/modes.json`: repository id, owner and name, base ref, base tip, mode and the time. With serve down the CLI answers `off` only from that record. With no row it holds. An `off` row counts only while its `readAt` is under 24 h old (agent default): an older, missing or unreadable record gives `sindri.unavailable`. While serve runs the discovery read (§3.5) rewrites the row of every synced repository each 15 min, so the record goes stale only after a day with serve down. So a repository that never opted in stays free of holds once Sindri has read it, and a box that never ran Sindri holds until it does.

Version rules. Additive fields do not bump `apiVersion`. A skill ignores a field it doesn't know. A reason code it doesn't know is still a hold. An `apiVersion` it doesn't know, or output it can't parse, is a hold whose next step is "Update the toolkit or reinstall Sindri". No skill keeps its own cached pass.

Three rules close the same-commit holes. A dismissed review, a deleted artifact and a changed policy each change an input digest. The service recomputes the local input digests on every read (§3.5). It never returns a stored `ready` as `current` when one differs.

### 3.3 The review receipt

The receipt says: this reviewer session, in this worktree, reviewed this diff with these lenses, and left these findings open.

It is a frozen `review` packet with the id `review-<number>-<first 12 hex of diffDigest>`. Sindri computes the id from the key and opens that folder. It scans nothing. A second `/review` of the same diff freezes a second record in that folder, and the newest one counts. `/review` writes `packet.json`, `index.json` and `review.json` from the state file it already keeps, then runs `aw-packets freeze --kind review`. The frozen hash is the receipt's digest. The fields `review.json` gains:

```text
target         repo, number, baseTip, mergeBase, head, diffDigest, reviewableDiffId
reviewer       provider, sessionId, sessionIdSource, worktree, startedAt, finishedAt
authors        the session ids and worktrees recorded for this branch, each with its role: author | fixer
lenses         each lens run, and each skipped with its reason
duplicates     ok(n findings) | stale | uncovered | notIndexed | toolError | timedOut | notRun,
               with the index commit, the count of symbols checked and the lens's own search
boundary       ok | failed | error | notConfigured
findings       id, severity, disposition (value, reason, setBy, agreedBy), failingCase, fixCommit, rerun,
               threadId, remoteState, fixAttempts
regression     one row per required suite: the catalog id, ok | failed | missing | unknown, and the head it ran on
```

Rules:

1. `reviewer.sessionId` in `authors` holds with `review.self`. So does a reviewer worktree that is an authoring worktree.
2. An empty `sessionId` holds with `review.unverified`. An `authors` list with no entry of the role `author` holds with `review.author.unknown`. So does an empty list or a missing authors file. Rule 1 counts both roles. Absence never passes.
3. The receipt is valid for one `diffDigest`. A fix, a re-indent, a rebase that changes the diff, or a lockfile change makes it `review.stale`. A base move that leaves the whole diff identical keeps it (open decision 3).
4. A blocking finding with no `fixCommit` and `rerun`, or whose remote thread is unresolved, holds with `review.open`. A local fix does not close a remote thread. A finding that is wrong has no fix commit. It closes when the author side rejects it with a reason and `agreedBy` names a reviewer session that is not in `authors`. That is the rule 9 has for `intentional`.
5. A finding with `fixAttempts` of 2 that is open again holds with `review.recurring` (issue 5222, PR 3: escalate after two correction attempts).
6. When the freeze fails, `/review` reports a blocker and the decision stays `review.missing`.
7. Only `duplicates: ok` is a clean scan. `stale` means the index commit is older than the merge base, or is not in the checkout. `uncovered` means the scan checked 0 symbols while source lines changed. A language the index does not read gives it every time. So `uncovered` holds only while the receipt has no `search`: what the duplication lens looked for by hand, and what it found. An empty `search`, or one that does not say what the lens looked for, counts as no `search`. Each of the other six values holds (§3.2), with one more exception: `notIndexed` passes when the policy says `duplicates.notIndexed: pass` (§3.6). An empty finding list under any of them proves nothing.
8. `boundary: error` means the dependency check could not run or ended with an exit it does not document. It holds. `failed` holds too. `notConfigured` does not.
9. A blocking duplicate finding stays open until it has a disposition. The author session may set `reuse`: the code now calls the existing owner. `intentional` needs a reason, and it counts only when `agreedBy` names a reviewer session that is not in `authors`. Until then the finding is open and holds with `review.open`. Any other value is no disposition (default, owner to confirm: open decision 13).
10. The `regression` rows carry the suite results to the decision, with or without a brief. `/review` gets the policy's suites from `sindri review policy` and keeps each one whose `when` globs match a changed path. It reads that suite's row in the evidence pack, as draft PR 5293 writes it (`pack.json`, `regression`). A row for this head that did not pass is `failed`. No pack, no row, or a row for another head is `missing`. A row with no head, or one it can't parse, is `unknown`. `/review` compares the heads when it freezes the receipt, and Sindri does not compare them again. So after a base move that leaves the diff identical, the rows stay good with the receipt (rule 3): the suite tested the same diff. Each value holds with the code of the same name, and the suite files no blocking finding beside it, so one failure gives one reason.
11. Sindri does not trust the list to be complete. Ph2 builds this check. It works out the required suites again from the policy and the diff. A required suite with no row in the receipt holds with `regression.missing`. A PR with no valid receipt already holds with a `review.*` reason, and then no `regression.*` reason is added.

**The session id.** One reader, `skills/_shared/session-id.sh`, prints the id and where it came from:

| Provider | Source | Checked |
|---|---|---|
| Claude Code | `session_id` in the hook input. A new hook that Ph3 builds keeps it for the skill to read | to verify in Ph3 |
| Codex, Cursor | `config/hooks/session-id-report.sh`, which today writes the id only inside a meta lane or a Sindri launch | to verify in Ph3 |
| Antigravity | none found | to verify in Ph3 |
| any, as fallback | an id the script generates once per worktree, kept in the worktree's git dir, with `sessionIdSource: worktree` | |

The fallback can't tell two sessions in one worktree apart. Rule 1's worktree check covers that case. Filling the "Checked" column for all four providers is the entry gate of Ph3: no receipt code merges before it.

**The author record.** Every skill that writes code appends its session id and worktree to the branch's author file: `shipRelease`, `specToProvenPR`, the `addressReview` implementers, `prChampion` (its fixes), `bugFixOrchestrator`, `bugHunt` and the `design-implement` skills. The file is `$AW_DIR/reviews/authors/<sha256 of the branch name>.jsonl`, since a branch name holds `/`. The key is the branch, because code exists before the PR has a number.

Each line says whether the branch's first author is known. The script that appends it sets the role: `author` while the branch has no PR, and `fixer` once a PR exists. So a fix by `addressReview` or `prChampion` on another author's PR adds a `fixer`. It keeps that session from reviewing its own fix, and it does not clear `review.author.unknown`.

**No author record.** A PR from another author, or a branch edited by hand, has no line with the role `author`, and running `/review` again can't make one. So it has its own reason, `review.author.unknown`, with owner `owner`. A person confirms the author: the Approve action on that reason records `review.approval.recorded` for the PR's `diffDigest`, through the approval path of §3.2. The hold then clears. A second `/review` of the same diff does not ask again. A push that changes the diff does, since someone else may have written it. Nobody writes the file by hand.

This stops an honest mistake, the same session reviewing its own fix. It does not stop an agent that lies about its id, and it is not meant to.

### 3.4 The frozen brief and the proof bundle

**The brief.** A scoping packet holds `brief.md`, `sources.json` and `acceptance.json` today, all checked for shape only. Ph7 adds one optional file, `scope.json`, as draft PR 5294 builds it. An older packet has no such file and keeps its hash.

```text
source       system, project
original     revision, capturedAt, approval {by, at}, requirements [{id, text}], exclusions [text], digest
             or unavailable: true with no requirements, when nobody can read the original
amendments   ordered: seq, reason, approval {by, at}, changes [{op: add | edit | remove, id, text}]
effective    effectiveDigest: the original with every amendment applied in order
```

- **The requirement id** is the id in `scope.json` (`REQ-1`). It is unique, and a removed id is never used again. Ph8 adds a `requirements` list to each acceptance item, so proof ties to a requirement by id and not by matching text.
- **The digests.** `original.digest` covers the original requirements and exclusions and never changes. `effectiveDigest` is the `scopeDigest` of the decision key (§3.2).
- **An amendment after the freeze** is a new freeze of the packet with one more entry in `amendments`. Nobody edits a frozen packet: `verify` fails on it. The link between two freezes is the unchanged `original.digest`. Sindri records the first `original.digest` it sees for a project. A later packet with another one holds with `scope.changed`.
- **The tracker moved.** A later issue description that differs from the frozen brief changes nothing by itself. It raises `scope.changed` until the owner keeps the frozen brief, or an approved amendment covers the change. To notice it, Sindri needs more than PR 5294 stores: the id, the revision and a text digest of each thing it read (project, document, milestone). Ph8 adds them as an optional `original.sources` list (open decision 17).
- **`approval {by, at}` in the file is a claim**, since an agent writes the file. The next paragraph says when it counts.

**Who may approve.** An agent writes the packet, so a field in the packet can't be the approval. An amendment, a deferral and a sibling assignment count only when the ledger holds a `review.approval.recorded` event that names the packet's digest. Only a person records one: with the Approve action in the app, or with `sindri review approve <digest>` from a terminal with no agent harness above it (§3.2). Until then the item is `missing`, and its reason is `scope.unapproved` with owner `owner`. It is not `proof.missing`: an agent can't clear it. The same event clears three other holds: `policy.changed`, `review.author.unknown` (§3.3), and `scope.changed` when the owner keeps the frozen brief. That last approval names the digest of the changed source.

An `elsewhere` approval also needs a real target. When Sindri reads the event it checks that the sibling PR is open or merged and that its brief claims the same requirement id. A closed or unrelated PR leaves the item `missing` with the reason `proof.missing`: a second approval would not help.

**The proof bundle.** A frozen `proof` packet. Its `acceptance.json` already ties each passing item to evidence with a path, a sha256 and a commit. Ph8 adds, per evidence entry: the entry point exercised (route or command), the expected and the observed result on base and on head, the persisted result where one applies, and the `preconditions` object of an evidence pack as PR 5293 defines it (services, the actor's role and seed, fixtures, reviewer access).

`ProjectProofReader` joins the brief and the bundle and returns one state per active requirement:

| State | Means |
|---|---|
| `verified` | evidence for this diff, hashes match, the reviewer can open it |
| `elsewhere` | assigned to a named sibling PR, with an approval event. It does not close the project |
| `deferred` | an amendment dropped or postponed it, with an approval event |
| `stale` | evidence exists for another diff |
| `missing` | none of the above. The reason is `scope.unapproved` while the item waits for an approval, and `proof.missing` otherwise |

A requirement another PR owns does not hold this PR. It holds the project: Ph15 closes a project only when every requirement is `verified` or `deferred` across the sibling PRs.

**No brief.** The policy key `brief` decides (§3.6). With `required` and no frozen brief: `scope.missing`. With `optional` and no frozen brief: no `proof.*` and no `scope.*` reason, and the decision carries the note `brief.none`. The regression suites of the policy still hold: their results travel in the receipt and need no brief (§3.3 rule 10).

### 3.5 One writer, the slot chain and the poll

One coordinator runs inside `sindri serve` on the pilot Mac. Everything that wants a decision sends it a PR: the Reviews page, the recheck verb, the poll, and later a board card.

**The slot chain.** Both event types share one idempotency key pattern: `review.readiness:<repositoryId>:<number>:v<slot>`, with the slot zero-padded to ten digits. This is the `TodoWrite.VersionKey` pattern (`Aw.Sindri.Core/Todos/TodoWrite.cs:47`). The newest slot is one seek with `ILedgerReader.LatestByKeyPrefix`. It needs no port change and no table.

1. The coordinator reads the poll digest once and resolves the key from it.
2. It appends `requested` at slot `n + 1`, where `n` is the newest slot. The payload holds the caller's actor, the key and `try`, the number of failed tries in a row before this one. `AlreadyRecorded` means another worker took the slot: this one stops.
3. It collects the observation and reads the receipt, the bundle and the policy.
4. It reads the poll digest again and recomputes the key. A difference is `moved`: it appends nothing and goes to step 6.
5. It appends `decided` at slot `n + 2`, the slot right after its own `requested`. `AlreadyRecorded` means a newer `requested` exists: the result is stale and the coordinator drops it.
6. One reread runs when the append was refused, when the read was `moved`, or when the PR is dirty. A trigger that arrives during steps 3 to 5 does not start a second collection. It marks the PR dirty. A dirty collection still records its decision, then runs exactly one more.

A gap to GitHub always remains between step 4 and step 5. That is why a decision is never a permit by itself: before any write a later phase authorizes, the caller asks for a recheck with `--expect-head`.

**The card.** The card's version and its hands-off flag live in `views.db`, and the append goes to `ledger.db`. No transaction spans both. So the ledger's order is the fence:

- The coordinator reads the card through the `board_card` rules: it samples the ledger head, waits up to 2 s for the projector, then reads. Past 2 s the answer is `card.unknown`. `decided` carries `cardId`, `cardVersion` and `cardReadAtSeq`, the sampled head.
- The projector applies events in order. When it applies `decided` and has seen a `board.card.flags.set` for that card above `cardReadAtSeq`, it writes the row as a hold with `card.paused`, never as ready.
- Views that are stalled or behind give `card.unknown`.

**Restart and bounds** (each an agent default unless tagged):

- After a start, the coordinator reruns a PR when the PR's newest event is a `requested`. It finds those PRs through the views row, which holds the kind of the newest event. It scans no log.
- A `requested` with no `decided` is not "Checking" by itself. A `moved` read leaves one too. The screen says "Checking" only while the coordinator runs a collection for the PR. At any other time the row shows "Out of date", or "Not checked" when the PR never had a decision (§6.2).
- A restart also compares each PR's digest with the digest in its newest `decided` and queues a run on a difference. This covers a crash while the dirty flag was set.
- Reruns start spread over 60 s.
- A collection has 120 s. Past that it records `observation.incomplete`.
- Three tries in a row stop the automatic retries. Only two things count as a try: an `observation.incomplete` decision, and a `requested` that a restart found with no `decided`. The next `requested` then carries `try` plus one. A complete decision or a person's Recheck sets it back to 0. A `moved` collection and its refused reread do not count, and the next `requested` keeps the number: the poll's next tick is their retry. So a PR whose checks finish one after another during collections raises no row.
- After a restart the coordinator can't tell a crash from a `moved` read: both leave a `requested` with no `decided`. It counts one try for either. It counts none when the `poll_cursor` row says the wait is not over: the limit ended that collection.
- **The stop is a stored fact.** On the third failed try in a row the coordinator records `decided` with `observation.stopped` in place of `observation.incomplete`. The app reads that code and counts nothing. When the third try is a `requested` that a restart found, the coordinator starts no collection. It appends a `requested` and then the `decided`, with the key of the one it found.
- A stopped PR drops to the slow poll and raises one Needs-you row. A PR past the page cap is the usual cause. When the slow poll sees a changed digest, it starts one collection. If that one fails too, it records `observation.stopped` again. An agent's `--recheck` does the same: only a person's Recheck or a complete decision sets `try` back to 0.
- A refused lease (`SND-LEASE-003`) is not a fence refusal. The coordinator waits for the lease and counts no try.
- When the one reread is refused too, the PR has no current decision until the next poll. Its row shows "Out of date".
- A 403, a 429 or a spent budget in the middle of a collection ends it with no `decided` and writes the `poll_cursor` row. It is a wait, not a try, like the lease case. The cause is GitHub's limit, not the PR.
- Closed and merged PRs are never collected. Neither are the PRs of a repository that does not take part. When Sindri syncs that repository, the discovery read below still reads its base tip.

**The poll.** Sindri has no webhook. The existing `Version` stamp misses a moved `main` and a flipped `mergeable` (§2.3 P12), so the poll gets a digest of its own:

```text
baseTip, head, mergeable, sha256(checks: name, appId, conclusion), unresolvedThreads,
reviews: id, state, editedAt; commentCount, newestCommentEdit
```

**Which repositories take part.** A repository takes part when Sindri syncs it and the mode record says `observe` or `enforce` for it. The **discovery read** keeps the record true. For every repository of the profile that Sindri syncs (`context.sources.github.repos`) it reads the base tip, and when the tip moved it reads the `readiness` block at that tip. It runs on start, every 15 min, and when the Reviews page opens, at most once a minute per repository. It writes the result to the mode record. This is the read that turns a repository on after its block merges (§3.7). For a repository that takes part, the poll's base-branch read every 60 s does the same job.

One digest costs four reads per PR, and two more per repository:

| Read | Gives | Kind |
|---|---|---|
| the pull | head, base ref, `mergeable` | REST, conditional |
| check runs of the head | part of the check hash | REST, conditional |
| commit statuses of the head | the rest of the check hash | REST, conditional |
| one GraphQL query | unresolved thread count, review ids with state and edit time, comment count and newest edit | GraphQL. It can't be conditional, so it always counts |
| the base branch, once per repository | `baseTip`, shared by the repository's PRs | REST, conditional |
| the repository's open pulls, once per repository | the live head of every open PR | REST, conditional |

- It returns one result per PR. One deleted PR does not fail the others.
- A REST read sends `If-None-Match`. GitHub does not count a 304 against the primary limit.
- **Fast tier, every 60 s:** at most 5 PRs. A PR qualifies when it is open, its repository takes part, and its newest decision holds on at least one reason that clears without a person (`wait`), or it has no decision yet. A PR that holds on `observation.stopped` never qualifies. The 5 with the newest activity win.
- **Slow tier, every 15 min:** every other open PR of a repository that takes part. Once on wake.
- **A base-only move** does not start a full observation. When the digest differs in `baseTip` alone, the coordinator rereads `mergeable` and the GitHub-required rules, computes the new merge base and `diffDigest` locally, and reuses the lists of the last complete observation. That is 3 requests, not about 12.
- **The live head comes first.** A push to a PR that shows "Can go to review" must not wait for the slow tier. While the Reviews page or a board shows such a row, the coordinator reads that repository's open pulls every 60 s and compares each head. A different head turns the row to "Out of date" at once and queues a check. Every read of one PR (the CLI, the route, the MCP tool, opening the panel) reads the pull first and compares its head before it answers. A stored `ready` is `current` only when a live-head read inside the last 60 s matched it. When that read can't be made or fails, the answer is a hold with `observation.pending` (§3.2).

The request budget. The worked case is a profile of 6 repositories. 3 take part, with 30 open PRs and 4 merges to `main` an hour. Every answer is unconditional:

| Part | Requests per hour |
|---|---|
| Fast tier: 5 PRs, 60 polls, 4 reads | 1,200 |
| Slow tier: 25 PRs, 4 polls, 4 reads | 400 |
| Base branch: 3 repositories, 60 polls | 180 |
| Base moves: 4 merges, 30 PRs, 3 reads | 360 |
| Full observations: about 20, 12 reads | 240 |
| Live heads: 3 repositories, 60 polls | 180 |
| Reads of one PR: about 60, 1 read | 60 |
| Discovery: 3 more profile repositories that are off, 4 timed reads and 10 page opens, 2 reads | 84 |
| Total, worst case | 2,704 |

The readiness budget is 3,000 requests an hour (agent default). A reserve of 200 for a person's Recheck sits inside the 3,000, so the worst case of 2,704 leaves it whole. The 2,704 mixes two kinds: 2,304 REST requests, which count against GitHub's 5,000 an hour, and 400 GraphQL queries, which count against GraphQL's own hourly points and never get a 304. The budget counts both kinds together until §11's question on the points cost is answered. The same token also serves the connections poller, the Reviews list and the board sweep, and the budget leaves them at least 2,000 REST requests.

The count of the hour's requests is read from `X-RateLimit-Remaining` on each answer, so a restart relearns it on its first reply. Ph1b adds that read: `GitHubApi` reads the header only for the zero case today (`GitHubApi.cs:209-212`).

**One gate for every request.** Every readiness request to GitHub reads the `poll_cursor` row first and sends nothing before its `backoff_until`: a poll, a restart rerun, a live-head read, the pull read of a one-PR answer, the discovery read and a Recheck. Two things write the row, and they differ:

- **Our own budget is spent.** Polls and reruns stop until the hour turns. A person's Recheck still runs from the reserve. An agent's `--recheck` gets `observation.pending` with the reset time as `retryAfter`.
- **GitHub answered 403 or 429.** Nothing is sent before the time GitHub named, a person's Recheck included. The reserve is our own count and GitHub's limit has none.

In both cases rows show "Out of date", and the Recheck button reads "Recheck at 23:00".

**Local inputs.** A receipt frozen by `/review`, a deleted proof file and a new amendment change no GitHub fact, so the poll can't see them. The service recomputes the local input digests each time it reads the row: receipt, proof, scope and policy. That is four small file reads, inside the 100 ms budget. On a mismatch, or when the projector is stalled, the answer has `current: false` and the app shows "Out of date". A skill that froze a packet then asks for a recheck.

What this does not stop: a person who presses "Ready for review" on github.com. The next poll records a decision that says so.

### 3.6 The `readiness` block and its defaults

The policy is the `readiness` block of `.agentic-workflow/repo.json`. Sindri is the only reader, and it reads the block at `baseTip`. No skill reads the block: a skill gets `mode`, the commands and every other setting from `sindri review readiness` and `sindri review policy`. So a PR can't loosen its own gate, and Sindri and the skill never disagree.

```json
{
  "readiness": {
    "version": 1,
    "mode": "observe",
    "bot": { "accountId": 1234567, "login": "example-bot[bot]", "cleanFormats": ["<an id this build ships>"] },
    "brief": "optional",
    "requiredContexts": [],
    "duplicates": { "notIndexed": "hold" },
    "boundaryCommand": null,
    "regression": [
      { "when": ["src/api/**"], "command": "regression.api", "budgetSeconds": 600 }
    ]
  }
}
```

The pilot's block names no bot:

```json
{ "readiness": { "version": 1, "mode": "observe", "bot": "none", "brief": "optional" } }
```

Ph2 adds `schemas/repo-config/readiness.schema.json`. `boundaryCommand` and `regression[].command` are ids from the repository's command catalog (`.agentic-workflow/commands.json`, which has a schema today), also read at `baseTip`. The block holds no shell text.

The defaults. Absence holds unless the base branch's policy opts out:

| Key | Type | Default when the key is absent | What absence means |
|---|---|---|---|
| the whole block | object | none | Mode is off. The command says so, gives no verdict and never exits 0. Skills keep the gates they have |
| `version` | `1` | none | `policy.unknown` |
| `mode` | `observe` or `enforce` | none | `policy.unknown`. Off is "no block" |
| `bot` | an object or `"none"` | none | `policy.unknown`. The owner must write an account or `"none"`. With `"none"` no `bot.*` reason exists and the decision carries the note `bot.none` |
| `bot.accountId` | a whole number above 0 | none | `policy.unknown`. So is 0 |
| `bot.login` | text | none | Optional. For people to read. Never matched |
| `bot.cleanFormats` | list of format ids | none | `policy.unknown`. An id this build does not ship is `policy.unknown` too. The shipped list is empty until Ph0 saves a real clean review with the date it was seen. Test formats live in the test project only. So a repository that names a bot holds until a real clean review was recorded for that bot |
| `brief` | `required` or `optional` | `required` | A PR with no frozen brief holds with `scope.missing` |
| `requiredContexts` | list of `{name, appId}` | empty | A floor. Each entry is required on top of GitHub's own set, matched by name and app id. It never makes GitHub's set known: while that set is unread the decision holds with `checks.required.unknown`, whatever the list says |
| `duplicates.notIndexed` | `hold` or `pass` | `hold` | A receipt with `notIndexed` holds with `duplicates.unknown`. `pass` covers `notIndexed` only. `stale`, a tool error, a timeout and a scan that did not run always hold, and no key turns one into a pass. `uncovered` holds until the receipt has the lens's own search (§3.3 rule 7) |
| `boundaryCommand` | catalog id or null | null | `/review` runs none. The receipt says `notConfigured`. No hold. With a command named, `failed` and `error` both hold |
| `regression` | list | empty | No regression gate. The decision carries the note `regression.none`. With a list, a suite that failed, did not run or can't be read holds with `regression.*`, brief or no brief (§3.3 rule 10) |
| `regression[].when` | list of path globs | none | `policy.unknown`. An empty list too |
| `regression[].command` | catalog id | none | `policy.unknown`. So is an id the base tip's catalog lacks |
| `regression[].budgetSeconds` | a whole number above 0 | 600 | The suite may run 600 s |
| any key the schema doesn't list, or a bad value | | | `policy.unknown`, with the key path in `detail` |

Two more rules:

- **`policy.changed`.** When the PR's diff touches the block and the base has one, the decision still uses the base's policy and holds with `policy.changed`. The owner clears it with `sindri review approve <digest of the head's block>`.
- **`policy.pending`.** When the head's block differs from the base's, the answer carries the note `policy.pending`: "The block in this PR takes effect after it merges."

The existing `reviewBots` key holds logins and stays for repositories whose mode is off. The decision never reads it. `sindri review policy --write` resolves each login to its account id once and prints it.

### 3.7 Turning it on

Before the first step, three things hold. Each has one check:

| Prerequisite | Check |
|---|---|
| Sindri runs | `sindri status` |
| The repository is in the profile, with a checkout Sindri can fetch into, and Sindri syncs it (`context.sources.github.repos`) | the `readiness` row of `sindri doctor` names what is missing |
| GitHub is connected, and the token can read the branch rules | the same row. When it can't, the row says "GitHub-required checks can't be read: every PR will hold" |

Then two actions by hand, per repository, once:

1. In the repository's checkout, run `sindri review policy <owner/name> --write`. It writes a starter `readiness` block into `.agentic-workflow/repo.json` on the current branch and checks the file as it writes. The starter has `mode: observe` and `brief: optional`. Its `bot` is `"none"` in every repository until Ph0 ships a clean format: a `bot` object with no shipped format would fail the command's own check. When `reviewBots` names accounts, the command prints each login with its resolved account id in its output, for the owner to add after Ph0. It writes none of that into the file, since JSON holds no comments. It prints each key as written, or `policy.unknown` with the key path.
2. Ship that change like any other and merge its PR.

Nothing else is a step. Sindri's next discovery read (§3.5) finds the block at the base tip and turns the repository on: within 15 min, or at once when the Reviews page opens. The poll makes the first decision for each open PR, and the Reviews list shows the cell. Until the PR merges, its page says "Readiness checks are off for this repository. The block in this PR takes effect after it merges." The same command is on the Off panel of every PR of a profile repository, with a Copy command button (§6.2), so nobody has to know it by heart.

`sindri doctor` is the place to look when something is off, not a step. Its `readiness` row lists each profile repository with its mode from the mode record: `off`, `observe` or `enforce`. It reads no open PR. `sindri review policy <owner/name>` reads the open PRs of the one repository the owner names and adds `off (PR 5301 sets observe)`. `sindri review policy <owner/name> --file <repo.json>` checks a block somebody wrote by hand.

For the pilot's block (`brief: optional` and `bot: "none"`), a PR with green checks, no open thread and a receipt gives a real "ready" as soon as Ph3 merges.

## 4. Safety limits

These hold in every phase:

1. No automatic merge, deployment, rule installation or provider rotation (issue 5222).
2. Observation first. Through Ph4a the app shows the decision and the skills log it. No skill changes what it does because of it: Ph4a adds a log line and nothing else.
3. Unknown means hold (issue 5222).
4. Sindri itself never marks a PR ready on its own. A person may: with the GitHub button, with the Reviews page's "Ready for review" action once that ships, or by typing `--ready` on their own command line. In Ph4b, in an `enforce` repository, a skill runs `gh pr ready` only for a `--ready` the person typed and a recheck that returned `ready` for the expected head. In an `enforce` repository Ph4b removes the `--ready` that `shipRelease` and `specToProvenPR` pass by themselves today.
5. Private things stay local: transcripts, source comments, credentials, personal identifiers, evaluation cases. Only reviewed synthetic fixtures and totals leave the box.
6. A learning proposal can't change the live policy. The owner promotes it through a normal PR, which passes this same gate.
7. Participation is per repository (§3.6). Removing the block on the base branch is the rollback for every skill phase.
8. No control in the app clears a hold by itself. A control starts work, copies a command, or records a person's approval. An approval schedules a recheck, and the recheck decides.

**The leak gate.** It exists: `Aw.Sindri.Core/Evolve/LeakGate.cs` runs rewrite, judge, terms, patterns, identifiers, verbatim, personal and the secret scrubber, in that order, and the first hit holds the proposal. Ph9 and Ph11 send a model provider only these fields of a correction: the reason code, the lens, the finding's severity and disposition, and the synthetic example a reviewer wrote. They never send a transcript turn, PR text, a path, a repository name or a login.

**Probe and receipt sources.** The allowlist of production probes (Ph17) and the deploy receipt sources (Ph16) live in untracked local config on the pilot Mac, under `$AW_SINDRI_HOME`. A file in the candidate branch can't add a probe.

## 5. Who owns what: Needs You and the card

Four open issues touch the same surfaces. The split:

| Thing | Owner | What this spec's PRs do |
|---|---|---|
| The one Needs You queue, its grouping, filters and empty-versus-unavailable states | issue 5250 | Emit one row source. The row's decision identity is the hash of the decision key plus its sorted reason codes. Build no queue, no filter, no grouping |
| Answering inline with a recommendation and evidence | issue 5251 | Supply the fields it shows: observed, decision, recommended option, tradeoff, proof links. Build no answer control. Ph14's row has one action, "Open the PR" |
| Resuming the waiting run exactly once after an answer | issue 5252 | After an approval, ask the coordinator for a recheck. The slot chain in §3.5 fences decision writes per PR. Issue 5252's fence is per run, node, attempt and card version. They are two different fences and neither replaces the other |
| One card through intake, build, review and verification | issue 5247 | Read the card id and version. Never create, merge or re-key a card. "Find the existing draft" in Ph13 is `IForge.FindPull` by head branch and marker, not card logic |
| Batched low-risk answers | issue 5254 | A readiness hold is never in a batch |
| The daily digest and quiet rules | issue 5255 | Emit one event per changed decision. Issue 5255 decides whether to show it |

Order: Ph14 can merge before issue 5250. Its row then shows in the Needs-you list that main has now. When issue 5250 lands, the row joins the grouped queue with no change here.

## 6. The surfaces

Four places show the same decision: the Reviews list, the PR page, Needs-you and the board card. None of them computes it. Each reads the views row. §6.1 to §6.3 are the shared rules. §6.4 to §6.7 are the places.

### 6.1 Words

The product already has four phrases near "ready". This spec adds one and does not reuse another's words:

| Word on screen | What it measures | Where it shows | Whose |
|---|---|---|---|
| **Can go to review** | this spec's decision is `ready` for the live revision | Reviews list, PR page, card | this spec |
| **Held** | this spec's decision is `hold` | the same three | this spec |
| **Nothing held** | the decision is `ready` and the PR is no longer a draft, so it has nothing to go to. Not "Ready": beside CI and REQUIRED CHECKS that word reads as ready to merge | the same three | this spec |
| **In review, held** | the decision is `hold` and the PR is no longer a draft | the panel header, the tooltip and the accessible name. Not the list cell or the card chip: the row's Draft chip already says whether it is a draft | this spec |
| Ready for review | GitHub's draft toggle: a person's action | the `.` menu of the Reviews spec. Planned: main has no such action yet | Reviews spec (2026-11-12) |
| review requested | GitHub asked a reviewer | the waiting chip | Reviews page |
| Review waiting | a review is requested and no verdict is in (`BoardReview.Waiting`) | the card | boards |
| Ready to merge, Can merge | checks, approval and no conflict | the Reviews spec's section and ready line, `BoardRadar.ReadyMerge` | Reviews spec, boards |
| Required checks | the profile's review block | the existing column and panel | Reviews page |
| **GitHub-required checks** | the contexts GitHub's branch rules need | the Readiness panel only | this spec |

The code's `verdict: ready` keeps its name. Only the screen says "Can go to review".

### 6.2 States

One state set for every place. The rows are in order, and the first row that matches is the state. So each decision has exactly one state. A place that can't show a state says so here. The glyph is a member of `StateGlyph`. The tone is a class of `StatusChip.axaml`, which has `ok`, `running`, `waiting`, `attention`, `error`, `neutral` and `draft`. A PR with an `unknown` reason that a person or an agent owns is Held, with that reason's own title, never "Couldn't check". The one exception is `observation.stopped`, which has its own row. `StateGlyph` on main has six: `None`, `Ok`, `Down`, `Stale`, `Profile`, `Warning`. Ph2b adds two, `Running` and `Held`, each with its drawing.

| State | When | List cell | Panel header | Card chip | Glyph | Chip tone |
|---|---|---|---|---|---|---|
| Error | the row can't be read, or serve is down | blank, and the list's existing error line | "Couldn't load readiness. Sindri isn't running." | none | `Down` | `error` |
| Off | no block at the base tip | blank | "Readiness checks are off for this repository." For a repository in the profile, also the turn-on line below | none | none | none |
| Checking | a collection for this PR runs now | Checking | "Checking… 40 s, reading threads" with the old reasons below, dimmed | Checking | `Running` | `neutral` |
| Not checked | no decision yet | Not checked | "Not checked yet. Recheck reads GitHub and your local review and proof records." | none | `None` | `neutral` |
| Paused | one reason is `card.paused`, whatever the others are | Paused | "You paused the card. No check runs." | Paused by you | `Warning` | `waiting` |
| Out of date, main moved | `current: false` and only `baseTip` differs | Rechecking | "`main` moved. Checking again." | Checking | `Running` | `neutral` |
| Out of date, pushed | `current: false` otherwise, a newer `requested` that no collection works on, or a stalled projector | Out of date | "Checked at `91aa0c2`. The head is now `4e5f6a7`." Other causes have their own words, below | Out of date | `Stale` | `waiting` |
| Can go to review | `ready`, `current`, and the PR is a draft | Can go to review | "Can go to review at `b7c8d9e`" | Can go to review | `Ok` | `ok` |
| Nothing held | `ready`, `current`, and the PR is not a draft | Nothing held | "Nothing held at `b7c8d9e`" | Nothing held | `Ok` | `ok` |
| Stopped | `hold`, and one reason is `observation.stopped`, whatever the others are | Stopped checking | "Stopped after 3 tries: the comment list is longer than 30 pages. Recheck to try again." | Stopped checking | `Down` | `error` |
| Couldn't check | `hold`, one reason is `observation.incomplete`, and no reason's owner is `owner` or `agent` | Couldn't check | "Couldn't check: `<cause>`. Trying again at 23:47." With the cause `Unavailable`: "Couldn't check: GitHub didn't answer. Trying again at 23:47." | Couldn't check | `Down` | `error` |
| In review, held | either Held state below, and the PR is not a draft | the same lead as a draft's (§6.3): "Needs you: 1 +1", "Waiting on CI" | "In review, held at `b7c8d9e`" | the same words as the cell | as the Held row it comes from | as the Held row it comes from |
| Held, on a person or an agent | `hold`, and a reason's owner is `owner` or `agent` | who acts first (§6.3) | "Held at `b7c8d9e`" | the same words as the cell | `Held` | `attention` for `owner`, `neutral` for `agent` |
| Held, waiting | `hold`, and every reason is a wait, `mergeable.unknown` and `card.unknown` included | the wait's words (§6.3) | "Held at `b7c8d9e`" | the same words as the cell | `Running` | `waiting` |

**Out of date, by cause.** The header names a new head only when Sindri read one. The cell and the chip say "Out of date" for all of them:

| Cause | Panel header |
|---|---|
| The live head differs | "Checked at `91aa0c2`. The head is now `4e5f6a7`." |
| Nobody could read the live head | "Checked at `91aa0c2`. Couldn't read the head from GitHub since then. Trying again at 23:47." |
| The head is the same, and another GitHub fact or a local record differs | "Checked at `91aa0c2`. The PR or its records changed since." |
| A newer `requested` that no collection works on | "Checked at `91aa0c2`. The last check didn't finish." |
| The projector stalled | "Checked at `91aa0c2`. Sindri's views are behind." |

The first cause in this order that applies gives the words.

Two Held rows for an agent and for a person share the `Held` glyph. They differ in tone and in their words ("Needs you", "Needs an agent"). `error` is for a failure only: Stopped, Couldn't check and Error. A hold on a person is a normal to-do and takes `attention`.

**Off, with a way on.** For a repository in the profile the Off panel has a second line, "To turn them on, run this in the repository's checkout and merge the change", then the command `sindri review policy <owner/name> --write` and a Copy command button. A repository outside the profile shows the first sentence only.

**Non-drafts.** A PR that is no longer a draft uses the same cell and chip words as a draft. "In review: Needs an agent: 2 +1" would be 31 characters in a 24-character cell, and the cell cuts from the right, which is the part that says who acts. The row's Draft chip (`ReviewsPage.axaml`, `IsDraft`) already tells the two apart. The marks in the mocks below (`✓`, `!`, `…`, `↻`) stand for `Ok`, `Held`, `Running` and `Stale`.

**Observing** is a modifier, not a state. Every repository starts in `observe`, so a mark in each cell would be on every row and would not fit 150 px. The list shows no mark per cell. The repository's section heading on the Reviews list, the row with its name, shows "readiness: observing" once. The card chip shows no mark either. The panel header, the tooltip and the accessible name keep the mark, and the tooltip adds "Skills don't act on this yet."

An out-of-date row never shows "Can go to review". That is the issue's rule: nobody upgrades a cached count to a pass.

### 6.3 Who acts first

"Held: 3 reasons" hides the one thing the owner needs: is it on me? The cell and the chip lead with who acts, in this order:

1. **Needs you: N** when a reason's owner is `owner`.
2. **Needs an agent: N** when a reason's owner is `agent`.
3. When every reason is a wait: **Waiting on Bugbot**, **Waiting on CI**, or **Sindri is checking**. With more than one of them the cell shows the first in that order.

N counts reasons. The cell shows the first line that applies, then "+M" when more reasons exist outside it: M counts those reasons too. "Needs you: 1 +2" is one reason on the person and two more on others. The tooltip and the accessible name list every reason's title from the table in §3.2.

Times use the two formatters the app has: `Labels.ReviewsAge` ("5 h", "2 d") on the list and the panel, `Labels.NeedsYouWaited` ("12m") on Needs-you. A failed read shows a clock time, since the person compares it with the wall clock.

### 6.4 Reviews list

**Layout.** Main ships a six-column grid: PULL REQUEST, AUTHOR, AGE, CI, REQUIRED CHECKS, DESIGN DOC (`ReviewsPage.axaml:94`, `:115`, widths `*,140,70,120,160,140`). The cell targets that grid. It is a seventh column, **READINESS**, 150 wide, between REQUIRED CHECKS and DESIGN DOC.

```text
PULL REQUEST                         AUTHOR   AGE   CI        REQUIRED CHECKS   READINESS            DESIGN DOC
#5231 Strict thread paging           thor     5 h   passing   none open         ✓ Can go to review   —
#5240 Log the decision in prChampion thor     2 h   passing   none open         ! Needs an agent: 2  Ph4a
#5244 Freeze the brief               thor     1 d   passing   1 open            ! Needs you: 1 +1    Ph7
#5249 Duplicate scan on every diff   thor     12 m  running   not read          … Waiting on CI      Ph5
#5251 Proof per requirement          thor     3 h   passing   none open         ↻ Out of date        Ph8
```

The cell holds at most 24 characters, not counting the glyph. The long sentence ("Checked at 91aa0c2. The head is now 4e5f6a7.") is in the tooltip and the accessible name, never in the cell.

**Narrow windows.** The PULL REQUEST column has a minimum of 240 px, and READINESS always stays. The sum for a full row:

```text
240 PULL REQUEST + 140 AUTHOR + 70 AGE + 120 CI + 160 REQUIRED CHECKS + 150 READINESS + 140 DESIGN DOC = 1,020
+ 32 row padding + 2 row border = 1,054 px.
The page is the window less the sheet less 48 px of page margin. With the sheet closed its edge tab shows, and the margin is 72 px.
```

When the page is narrower than the row needs, columns leave in this order, one at a time:

| Step | Column that leaves | Row needs | Fits |
|---|---|---|---|
| 0 | none | 1,054 | a window from 1,126 with the sheet closed |
| 1 | DESIGN DOC | 914 | a 1000 window: 928 px with the sheet closed, 952 px where the open sheet covers the page |
| 2 | AUTHOR | 774 | |
| 3 | REQUIRED CHECKS | 614 | a 1280 window with the default 520 sheet: 1280 - 520 - 48 = 712 px |
| 4 | AGE | 544 | |
| 5 | CI | 424 | a 1280 window with the widest sheet, 760: 472 px |

Below 424 px the page scrolls sideways. A column that left keeps its text in the row's accessible name and in the row's tooltip. Ph2b ships frames that check the sum: a 1000 window, 1280 with the 520 sheet (three columns gone, the title gets 338 px), 1280 with the 760 sheet (five gone), and text scale 1.3.

**Which rows.** A row gets a cell when its repository takes part and the PR is in the "Yours" group. A "Waiting on you" row gets none: the question belongs to the author. A PR that is no longer a draft still gets a cell, with the words of §6.2: "Nothing held" when the decision is ready, and the same lead as a draft's for a hold, with the tooltip "In review, held: `<first reason>`".

**When the Reviews spec's sections land.** That spec (2026-11-12, §5.1) replaces the columns with sections and one reason chip, and folds Drafts. The cell's words then become the reason chip of a row in Drafts. A draft that needs the owner unfolds the section. That change belongs to the PR that builds the sections, not to a phase here.

### 6.5 PR page: the Readiness panel

The panel is the first panel, above "Required checks". The page's other panels keep their order.

```text
Readiness · observing                                         [ Recheck  g k ]    
Held at b7c8d9e · checked 5 min ago

 Needs an agent
  ! The independent review is for an older diff          [ Copy command ]
      Run /review on b7c8d9e in a fresh session
  ! Proof for REQ-2 ran on an older diff                 [ Copy command ]
      "Remind the borrower two days before the due date"
      Re-run the evidence for REQ-2
 Waiting
  … Bugbot's last clean review is on an older commit
      Wait for Bugbot on b7c8d9e                         review 2291

Read and good: GitHub-required checks 6 of 6 · 0 open threads of 14 (all pages read) · no conflict
```

- **Header.** The head and the age. The base tip and the policy revision are in the header's tooltip, not on the line.
- **Groups.** Reasons group by who acts, in the order of §6.3. Each reason is two lines: its title, then its next step. Both come from §3.2. For the six reasons that have a `nextOwner`, the next step is that text, so the app never tells the owner to ask the owner. A reason about a requirement has one more line between them: the requirement's own words from the brief, taken from `detail`. An id alone doesn't tell the person what is missing.
- **One control per reason, and only ones a phase builds.** "Copy command" copies the skill call or the CLI line (Ph2b). For `threads.open`, `bot.adverse` and `review.open` the control is the existing "Send as fix task", which opens the fix sheet the page has today (Ph2b). A wait has no control. Neither has `observation.stopped`: its way on is the Recheck button in the header.
- **Approve.** A reason whose way out is a person's approval has an **Approve** action (Ph2b): `policy.changed`, `scope.unapproved`, `scope.changed` and `review.author.unknown`. On `scope.changed` the action reads **Keep the frozen brief**. The row shows what is approved first: the old and the new block, the items the amendment changes, or the changed source beside the frozen brief. For an unrecorded author it shows the reviewer's session and worktree from the receipt, beside the authors of the branch's commits. The app calls the approve route (§3.2), which records `review.approval.recorded`, and Sindri checks again. The approve command is never offered to copy.
- **Is anyone on it: later work.** The panel does not say whether a session works on a reason. The table it would read (`view_session_links`) exists, and nothing on main writes `session.linked`. A wrong "nobody" would start a second agent. The line comes back when a phase adds the writer.
- **Sources.** The app builds each link from the host, the repository and the id. It never opens a URL stored in a record.
- **"Read and good"** lists what Sindri read and found good, with counts. "0 open threads of 14 (all pages read)" is the difference between verified empty and unknown.
- **Recheck.** It answers within 2 s (issue 5222, performance sweep) with the Checking state. The button stays enabled and focusable while a check runs: a disabled control can't keep focus in Avalonia. It ignores the press, and its accessible name and tooltip read "Recheck, a check is running". When the budget is spent it reads "Recheck at 23:00". A failed POST shows "Couldn't start the check" under the header and re-enables the button.
- **Loading and error.** The panel uses the four states the page's panels have (`ReviewPanelState`): a one-line placeholder while it loads, rows, the empty words of "Not checked", and the error line of §6.2.
- **Ready.** For a draft: "Can go to review at `b7c8d9e`", the "Read and good" line, and one sentence: "Mark it ready on GitHub, or by running prChampion with --ready." The panel has no button of its own for that. The sentence names no menu, since main has no "Ready for review" action in the app. The PR that ships that action adds the menu to the sentence. For a PR that is not a draft: "Nothing held at `b7c8d9e`" and the "Read and good" line.

**The `.` menu's "Ready for review".** The Reviews spec plans that action (its §4.1 row 12). Main does not have it yet, and no phase here builds it. When it ships it is a person's own click and stays enabled. While the readiness decision is `hold`, the menu row shows the first reason's title beside it: "Ready for review · held: the independent review is for an older diff". A decision that is out of date is a hold too (§3.2). With readiness off there is no decision, and the row shows no title. The next poll records what the person did. The Reviews spec holds the same sentence.

### 6.6 Needs-you

**Until Ph14 merges, a hold shows only on the Reviews page.** Ph14 builds these rows, and it needs the board work (§7). Nothing here is v1 behavior.

A row appears only when a person can resolve the hold: a reason whose owner is `owner` in §3.2. Waiting on CI, on Bugbot or on an agent is never a row. Three named exceptions, and one case to know:

- `card.paused` raises no row: the owner did that.
- `sindri.unavailable` raises no row: with Sindri down the app has no data, and its own "not running" state says so.
- `tool.error` raises no row: it is the answer of one command, not a stored decision.
- A PR whose automatic retries stopped after three tries (§3.5) holds with `observation.stopped`, whose owner is `owner`. So it raises a row like any other. `observation.incomplete` raises none: Sindri still tries.

The row has its own kind, `review-hold` (a new `NeedsYouKind`): label "review · held", CLI `sindri review readiness <pr>`. A row about a PR has the PR as subject, opens the PR page's Readiness panel, and has one action, **Open the PR**. A row about a repository has the repository as subject, opens that repository's section of the Reviews page, and has one action, **Open the repository**. One row per decision identity (§5).

One mock per trigger. Each is a title, one line of why, and the action:

```text
Needs you
 Couldn't read which checks GitHub requires                    toolshed/loan-desk#14 · 12m
   The GitHub connection can't read the branch rules. Give it read access.                   [ Open the PR ]

 The brief for "Loan reminders" changed after the freeze       toolshed/loan-desk#14 · 3h
   2 items differ from the frozen brief. Keep the frozen brief, or ask for an amendment.      [ Open the PR ]

 No frozen brief for "Loan reminders"                          toolshed/loan-desk#14 · 1d
   The policy needs one. Run aw-packets freeze --kind scoping <packet-dir>, or set brief: optional on main.   [ Open the PR ]

 This PR edits the readiness policy                            toolshed/loan-desk#21 · 20m
   Open the PR to read the old and the new block, then approve or leave it held.             [ Open the PR ]

 The readiness block has a key Sindri can't read               toolshed/loan-desk · 2d
   readiness.bot.accountId is missing. Fix the block on main.                                [ Open the repository ]

 A clean Bugbot review didn't come from the account in the policy, or someone edited it   toolshed/loan-desk#14 · 8m
   Check who wrote review 2291. Fix the account in the block, or ask Bugbot for a new review. [ Open the PR ]

 A finding came back after two fixes                           toolshed/loan-desk#14 · 40m
   "Stale tab overwrites the due date". Fix it by hand, or have an agent reject it with your reason. [ Open the PR ]

 The duplicate scan could not run                              toolshed/loan-desk#14 · 1h
   The repository has no code index. Run sindri repo onboard ~/repos/loan-desk, then /review.  [ Open the PR ]

 Couldn't fetch this PR's commits                              toolshed/loan-desk#14 · 25m
   Sindri can't fetch into the repository's checkout. Check its path in Settings.            [ Open the PR ]

 This build can't read the proof packet                        toolshed/loan-desk#14 · 2h
   The packet is a newer version. Reinstall Sindri: scripts/install-cs.sh                    [ Open the PR ]

 Sindri stopped checking this PR                               toolshed/loan-desk#9 · 2h
   Stopped after 3 tries: the comment list is longer than 30 pages. Recheck to try again.    [ Open the PR ]
```

The other `owner` reasons use the same shape with their title and next step from §3.2, `nextOwner` where it exists: `duplicates.stale`, `boundary.unknown`, `review.author.unknown` and `scope.unapproved`.

An approval never waives missing proof: it schedules a recheck. An answer from a session, or a timeout default, changes nothing. The empty state and the stale-source state belong to issue 5250.

### 6.7 Board card

The chip sits on the card that the boards work draws (issue 4916, the board view PR). Main has the card's data (`BoardPrStatus`) and no card view under `src/Sindri/Aw.Sindri.Ui`. So the chip is in Ph14 and Ph14 needs that PR.

```text
┌────────────────────────────────────┐
│ ENG-412  Loan reminders            │
│ loan-desk#14 · draft               │
│ CI passing · Review waiting        │
│ ! Needs an agent: 2                │
└────────────────────────────────────┘
```

The chip takes its words, glyph and tone from §6.2 and §6.3. Every state of §6.2 has a chip or says "none". A click or Enter opens the PR page's panel. The card stores no readiness: it reads the views row by its PR.

The project card in Ph15 adds one line with every state of §3.4 that is not zero: "2 verified · 1 missing (REQ-3) · 1 on a sibling PR · 0 stale · 0 deferred" drops its zero parts.

### 6.8 Keyboard, screen readers and text size

These follow the app's existing rules.

- **Keys.** Recheck is `g k` on a focused Reviews row and on the PR page (agent default). It is not a form of R: the Reviews spec binds `R` to re-rank on the same list, and its key grammar allows no key that differs from another only by case. `g` then a letter is that spec's form for a second action, and `g k` is free in both specs. Its palette entry is "Recheck readiness", action id `review.readiness.recheck`. This revision adds the row to the keys table of the Reviews spec, the one place the app's keys are listed. "Copy command" and "Send as fix task" are buttons in tab order after their reason. Enter on the list cell or the card chip opens the panel.
- **Names.** Every control has an `AutomationProperties.Name`. On the list the grid is `AccessibilityView=Raw`, so the row's own name is the only one read: Ph2b adds the readiness sentence to `ReviewRowViewModel.AutomationName`. The row's and the chip's name hold the full sentence: "Readiness: held at b7c8d9e. Needs an agent: 2 reasons. The independent review is for an older diff. Proof for REQ-2 ran on an older diff." The observing mark reads "observing only", and a non-draft's name starts "Readiness: in review, held".
- **Shape and word, never color alone.** Each state has a glyph from `StateGlyph` and a `status-chip` tone (§6.2) beside its words.
- **Announcements.** When a check ends, the panel's live region announces once, politely: "Readiness check finished: held, 2 reasons" or "can go to review". A screen reader may speak no live announcement, so the panel header is focusable text that holds the same result.
- **Contrast.** The dimmed old reasons of the Checking state keep 4.5:1 against the panel.
- **Focus.** A recheck moves no focus. Focus stays on the row or the Recheck button, which stays enabled (§6.5).
- **Text size.** At text scale 1.3 the cell truncates with an ellipsis and keeps the full text in its name and tooltip. Panel lines wrap. Rows grow. Nothing clips.

### 6.9 Speed

Budgets, measured at p95 in the app (issue 5222, performance sweep): 200 ms to show a cached decision, 100 ms for the local evaluation with no GitHub read and no fetch, 2 s to acknowledge a recheck. GitHub's latency and the git fetch are reported apart. Ph2b measures all three in the PR that ships the cell.

## 7. Phases

The issue's 17 PRs become 20, plus one check with no code. Three are split, none is dropped, and every initiative keeps its PRs.

- **Ph0 is new and has no code.** It answers the Bugbot question and starts the baseline count before anything depends on them.
- **Ph1 splits into Ph1a and Ph1b.** Ph1a fixes three silent truncations in reads that exist. It changes no port. Ph1b adds a port.
- **Ph2 splits into Ph2 and Ph2b.** Ph2 carries the record, the coordinator, the slot chain, the routes and the CLI: the writer never ships without its fence. Ph2b carries the Reviews cell, the panel and the poll, so the owner sees a decision four PRs in.
- **Ph4 splits into Ph4a and Ph4b.** Ph4a only logs. Ph4b changes what the skills do.
- **Ph5 and Ph6 shrink.** PR 5179 landed their rules as review lenses.
- **Ph11 comes before Ph10.** A proposal needs only the evals that exist. Deleting a rule (Ph12) needs the full matrix.
- **Ph16 moves earlier.** Reading a deploy receipt needs nothing from the board.

If Ph2 passes the repository's PR size limit, the pure Core evaluator (`ReviewReadiness`, `BugbotVerdict`, the reason table) goes out first as its own PR. The writer still waits for the fence.

### Ph0 Bugbot check and baseline count

No product code.

- Do: on the pilot repository, open one draft PR and one ready PR, each with a clean commit and then a commit with a planted defect. Record what Bugbot posts, from which account id, on which commit, and whether it reviews the draft. Save the four answers as Forge fixtures. Write one script that counts, per week, human corrections and repeats from the `addressReview` state files that exist.
- Exit: the fixtures are in the tree and replace the synthetic ones in Ph2's tests, the real clean format is in the shipped list with the date it was seen, the `bot` object for that repository is known, and open decision 2 has its facts.
- Needs: the baseline script needs nothing and starts in wave 1 on the pilot repository. The Bugbot check needs the owner to name one repository where Bugbot runs (open decision 11, second ask). It takes about a day, changes no mode there, and runs the day the answer arrives, beside the pilot. Until then the shipped list of clean formats is empty, so a repository that names a bot holds with `policy.unknown` (§3.6).

### Ph1a Forge: complete reads

Makes existing reads fail loudly when GitHub cuts them. No port change.

- Changes: `GitHubApi.All` returns a typed failure at the page cap and on an off-host link. `GitHubForge.CheckRuns` and `CommitStatuses` return `More` as a failure. `ThreadFlags` pages `reviewThreads` by `endCursor` and checks `totalCount`.
- **State:** nobody has drafted this. Draft PR 5321 (below) leaves the display reads as they are and says so. Its new reading has the same four cases right, on its own code path.
- Tests: ThreadBeyondFirstPage, ValidEmptyAndIncomplete, ForeignContinuation, BoundedReplay, each on the display reads.
- Needs: nothing. It edits `GitHubApi.cs`, as PR 5321 does, so it goes in after it. No decision reads the display path, so no later phase waits for Ph1a.
- Rollback: revert. Display reads then cut lists as they do today.
- Risk: a PR with more than 2,000 comments (20 pages of 100, `GitHubApi.cs:48`, a code fact) now shows an error line on Reviews where it showed a short list. That is the intent.

### Ph1b Forge: the observation

**The reading is being built in draft PR 5321** (branch `proof5222/01-forge-reads`, plan position 01, read at `81458045f9`, from outside the team). Nobody else starts it.

Built there, and this spec takes it as written (§3.1):

- `Observe` returns a `PullObservation` with named gaps, the retry time after a throttle, the repository id, the merge base, and numeric account ids.
- Every list has a 30-page limit. The collector checks counts against GitHub's own total.
- Required checks come from the base branch's answer and its rulesets, each context with the app it is bound to. An unread policy is unknown, never empty.
- The file adapter is incomplete until a test seeds it. The CLI has `aw-forge-fake observe`.
- Tests there: ThreadBeyondFirstPage, ValidEmpty, ForeignContinuation, MovingTarget (head and base tip), RequiredContextIdentity, TrustedReviewIdentity, BoundedReplay.

Open work after PR 5321. Each line is a difference from this spec:

1. **The second look compares the head and the base tip only.** The failing case: the collector reads the threads, then a reviewer opens one, then it reads the checks. The head is the same, so the reading is complete with 0 open threads. Open decision 19.
2. **A review has no edit time and no editor.** Threads and comments have an edit time, with no editor. The failing case: someone edits a Bugbot review into the clean text. The account and the commit still match, so it reads as clean. Open decision 19.
3. `Observe` sits on `IForge`, beside `Merge` and `Push`. This spec wants the read-only `IForgeReads` and the architecture test (§3.1, TP-15). Ph2 can split it out.
4. An unread policy makes the whole reading incomplete. Its gap kind is `PolicyUnknown`, so Ph2 maps it as §3.1 rule 4 says.
5. It does not refuse a short sha (§3.1 rule 7).
6. **A moved target is a gap there**, of the kind `TargetMoved`, in an incomplete reading. This spec has a third completion, `moved`, and it is not a failed try (§3.5). Ph2 maps the gap to `moved`. The failing case without it: three pushes during three readings stop the automatic retries.
7. Not there yet: the poll digest of §3.5, conditional requests, `X-RateLimit-Remaining` and `X-RateLimit-Reset` from every answer, and the token scope note in `docs/csharp/forge.md`. Ph2 needs the digest and the two headers before it can merge.

- Tests to add: one of the two required reads fails and `required` is `unknown`. A short sha is refused. A thread opened between two pages gives `moved`. An edited review is never clean.
- Needs: nothing. PR 5321 reads through its own strict path, so it does not wait for Ph1a.
- Rollback: turn the reader off. The policy then gets `observation.incomplete`. It never falls back to the display cache.

### Ph2 Sindri: the decision, its writer and its fence

**The outside session has started this** (branch `proof5222/02-readiness-decision`, plan position 02, read at `675b46f783`, no PR yet, stacked on PR 5321). Nobody else starts Ph2. The branch holds four ports (`IProjectProofReader`, `IReadinessDecisions`, `IReadinessPolicySource` and `IReviewReceipts`), four tool errors and the pure decision `ReviewReadiness`, all in Core. `GetReviewReadinessService` is a stub with red tests. No writer or route exists there. Draft PR 5354 (plan position 08b, stacked on this branch) adds the reader behind that port.

This spec takes the error family as it is: `SND-READY-001` (the policy is invalid), `-002` (no proof reader), `-003` (no receipt store) and `-004` (the decision could not be recorded). A new tool error of this spec takes the next free number of that family.

Open work on the branch. Each line is a difference from this spec:

1. **Reason codes match `[A-Z-]+`** (`PROOF-MISSING`, `PROOF-STALE-HEAD`), and the decision takes them verbatim. This spec has dotted lower-case codes from one table (§3.2). The failing case: a skill or the app looks up `PROOF-MISSING`, finds no row, and shows no owner and no next step.
2. **A requirement on a sibling PR holds this PR** with `PROOF-SIBLING-ONLY`. This spec holds the project, not the PR (§3.4). The failing case: two PRs that split three requirements wait for each other for ever.
3. **Only `Verified` satisfies a requirement.** This spec also accepts `deferred` with an approval event (§3.4). The failing case: the owner approves the deferral of REQ-3 and the PR still holds.
4. `Owner` is free text. This spec has six tokens (§3.2).
5. **With no proof reader every decision holds.** This spec gives no `proof.*` reason when `brief` is `optional` and no brief exists, with the note `brief.none` (§3.4). The failing case: the pilot, which needs no brief, could show no "ready" before Ph8.


- Changes: `Core/Reviews/ReviewReadiness.cs`, `BugbotVerdict.cs`, the reason table as one Core type, the policy reader and `readiness.schema.json`, `Features/GetReviewReadiness/` with the coordinator and the slot chain, the fetch, the three verbs, the four routes of §3.2 (readiness, recheck, policy, approve), the checks for 004, 008, 009 and 404, the MCP tool, the three ledger events, `view_review_readiness`, the fencing, the `sindri doctor` row. `ReviewSummaryReader` is not changed: its `Newest` fallback stays for display and is never an input. The mode record. The harness check on `sindri review approve`. The required suites, worked out from the policy and the diff (§3.3 rule 11). The discovery read (§3.5). The `poll_cursor` row and the gate every readiness request passes: Ph2 already sends requests, through the coordinator, the restart reruns and the recheck verb, so the gate ships with them.
- Docs: `docs/csharp/sindri.md` (routes, verbs), `docs/sindri/errors.md`, the AGENTS.md Commands line, `Usage.cs`, `src/Sindri/aot-smoke/expected.txt`, the event catalog, the API goldens of all four routes.
- Tests: ExplicitBotClean, BotCounterexamples, SameHeadChangedInputs, DuplicateDeliveryOneWriter, PushBetweenPages, RestartAfterAppend. Add: an older worker's `decided` is refused after a newer `requested`. A comment posted during a collection gives one decision and one reread. A check named like an instruction reaches a session fenced. `repo.json` is read at `baseTip`. Each row of the "can't give a decision" table. The six reasons of the `nextOwner` table carry it for a person, and neither a session caller nor a CLI under an agent harness gets it. `next` is the same for both. The third failed try in a row records `observation.stopped`, also when a restart finds the third `requested`. A receipt with no row for a suite the diff requires holds with `regression.missing`. A policy that names a clean format the build doesn't ship holds with `policy.unknown`, and the shipped list is empty. Test formats live in the test project. A lane session that can read the token runs `sindri review approve`: it is refused and the item stays `missing`. With serve down and no mode record the answer is `sindri.unavailable`, never off. GitHub's required set is unread and `requiredContexts` names `build`: the decision holds. A restart inside a `Retry-After` wait sends no request before the time in the `poll_cursor` row: no rerun, no one-PR read, no Recheck. A 429 in the middle of a collection on three PRs raises no Needs-you row. A block merged into a repository that was off turns it on at the next discovery read, with nobody pressing anything. With serve down, a mode record older than 24 h answers `sindri.unavailable`. The live head can't be read and the stored decision is `ready`: the answer is a hold with `observation.pending`. `POST /sindri/reviews/approvals` from an agent session answers `SND-AUTH-002` and writes no event. An unsynced repository, a missing connection, a connection that needs sign-in and an unknown PR each answer their own code from the readiness and recheck routes. The policy query gives each row of its table: a repository Sindri never synced is `off`, and so is one with no row on a box with no GitHub connection. A record that says `observe` gives `observe` in all three cases, with its note. A record that says `enforce` gives 004 for a repository removed from the sync list and 008 with no connection, never `off`, also when the row is older than 24 h. So does a missing row when the views hold a decision.
- Needs: Ph1b, its open work 1, 2 and 7 included. Until Ph3 merges, the receipt reads `review.missing`.
- Rollback: first set `mode: observe` in each repository that enforces, as Ph4b's rollback does. Once Ph4b has merged, revert Ph4b too: without the verbs `shipRelease` can't read the mode and opens drafts. Then turn the verbs off. Before Ph4b no skill acts on the answer.

### Ph2b Sindri: the Reviews cell, the panel and the poll

- Changes: the READINESS column, the Readiness panel with Recheck, "Copy command" and "Send as fix task", the state set of §6.2, the accessibility rules of §6.8, the poll with its tiers and budget, the base-only refresh. The two new `StateGlyph` members, `Running` and `Held`. The Approve action, which calls the approve route of Ph2. The readiness sentence in `ReviewRowViewModel.AutomationName`. The column rules for narrow windows. The `g k` key. The live-head read. The discovery read's third trigger: opening the Reviews page. The Off panel's turn-on line with its Copy command. The "readiness: observing" words on a repository's section heading. The requirement's own words on a reason's second line.
- Tests: MissingProofStaysVisible. Add: a ready row whose live head can't be read names no new head. Every state of §6.2 on the list and the panel as frames, each reason code of §3.2 alone gives exactly one state (`mergeable.unknown` gives "Sindri is checking", `observation.incomplete` gives "Couldn't check", `observation.stopped` gives the cell "Stopped checking" and the header "Stopped after 3 tries"), no panel line says "ask the owner" in any case, for all six codes with a `nextOwner`, or names a retry time after the stop, a moved `main` shows "Rechecking" and costs 3 requests, a spent budget shows "Recheck at", the announcement fires once. The three budgets of §6.9. Frames at a 1000 window, at 1280 with the 520 sheet and with the 760 sheet, and at text scale 1.3, each checked against the sum of §6.4. Three `moved` collections in a row raise no Needs-you row. A push to a PR that shows "Can go to review" turns the row to "Out of date" within one 60 s tick. The longest cell text, "Needs an agent: 12 +1", fits 24 characters on a draft and on a non-draft row. No cell carries an observing mark and the section heading does. The Off panel shows the command only for a profile repository.
- Needs: Ph2. UI PRs carry before-and-after shots and pass the adversarial design review.
- Rollback: hide the column and the panel. The poll stops.

### Ph3 Skills: the review receipt

- Entry gate: the session-id table of §3.3 is filled for all four providers.
- Changes: `skills/_shared/session-id.sh`. `prepare-diff.sh` prints `base_tip` and the whole-diff digest. `/review` writes and freezes the receipt (§3.3), with the `regression` rows of rule 10. `addressReview` (Step 9 and Step 10) links finding, failing case, fix commit, rerun, reply and the remote thread's state. Every authoring skill named in §3.3 appends to the author record. A new hook under `config/hooks/`, with its per-provider adapters and install step (`.agents/rules/hooks.md`), keeps the Claude Code session id where `session-id.sh` reads it.
- Docs: `skills/_shared/review-file.md`, and a new `skills/_shared/readiness.md` that every skill links, so "a hold is a hold" has one copy. It also holds the stop rule: after one `--recheck` that returns `observation.moved`, a skill stops and reports the race. It does not recheck again.
- Tests: IndependentFinalDiff. A reviewer who authored an earlier fix is rejected. No session id holds with `review.unverified`. A re-indent makes the receipt stale. The hook's bash suite, per provider. A branch with no author record holds with `review.author.unknown` until a person approves. A `fixer` line from `addressReview` does not clear it. After the approval a second `/review` of the same diff does not bring it back. A repository with no brief names a suite for `src/api/**` and the PR touches that folder: a failed run, no run, no pack and an unreadable row each hold with their `regression.*` code. A branch named `skills/x` gets one author file.
- Needs: Ph5, since both edit `skills/review/SKILL.md`, and the receipt contract in §3.3. A builder can write it beside Ph2. It merges before Ph4a. Until Ph6 merges no pack holds a `regression` row, so a repository that names a suite holds with `regression.missing`.
- Rollback: stop writing receipts. Open passes go to `review.missing`.

### Ph4a Skills: log the decision

- Changes: `prChampion` Step 3 calls `sindri review readiness --recheck --expect-head <head> --json` and appends one row to `$AW_DIR/pr-champion/shadow.jsonl`. A plain read would start no check and log `decision.none`. Nothing else changes: `shipRelease` still opens what it opens, Step 2 still runs, the four old gates still decide. A repository whose mode is off appends nothing.
- The row: `{at, repo, number, key, oldGates: {head, checks, bots, threads, mergeable}, decision: {verdict, reasons: [code]}, current, checkedHead, exit, agreed}`. `agreed` is true when "all four old gates pass" equals "`verdict` is `ready`". A row with `current: false`, `tool.error`, `sindri.unavailable` or `observation.pending` has no `agreed` value: it is counted apart. `skills/_shared/scripts/shadow-report.sh` prints the disagreements as one table.
- Tests: ProviderParity (the same fixtures through the four provider wrappers give the same sorted reasons and no write). Add: with serve down the skill behaves as before.
- Needs: Ph2, Ph2b, Ph3.
- Rollback: remove the block on the base branch.

### Ph4b Skills: enforce

- Changes: every change here applies only where the mode is `enforce`. With `off` or `observe` the three skills do what they do today. That includes an `observe` that Sindri answers from the mode record. The one exception is a Sindri that is down (Rollback, below). `shipRelease` opens the PR as a draft and stops passing `--ready` by itself. It prints "opened as a draft: readiness is on for this repository". `specToProvenPR` step 9 stops passing `--ready` by itself too. `prChampion` no longer runs `gh pr ready` before Step 3. The shared decision replaces the four gates, the `reviewThreads(first:100)` query and the `|| echo '[]'`. For a typed `--ready` the skill rechecks with `--expect-head`, runs `gh pr ready`, reads the PR back and reports a race. It never moves an existing public PR back to draft without the owner.
- How a skill learns the mode: before a PR exists, `shipRelease` asks `sindri review policy <owner/name> --json`. Four answers open a draft: `enforce`, a hold such as `sindri.unavailable`, an error, and output it can't parse. The last three do because the skill can't rule out `enforce`. A repository that never opted in gives none of them while Sindri runs: with no row in the mode record, or a row that says `off`, the query answers `off` for a repository Sindri doesn't sync and on a box with no GitHub connection (§3.2). Two exceptions. First: Sindri syncs the repository, its mode record has no row yet or can't be read, and the read of its base tip fails. Then the answer is a hold, and `shipRelease` opens a draft. Second: the mode record is damaged and can't be read, and Sindri doesn't sync the repository, has no GitHub connection or needs sign-in again. Then the answer is an error with exit 2 (§3.2), and `shipRelease` opens a draft too. `prChampion` asks the same way, and on those three it runs no `gh pr ready` and reports the hold. `specToProvenPR` asks before step 9. On any of the four it passes no `--ready` by itself.
- Tests: DraftWithoutProof, ReadyRace. Serve is down on an `enforce` repository and `shipRelease` gets `sindri.unavailable`: it opens a draft. In an `observe` repository and in an `off` one `shipRelease` opens a ready PR and passes `--ready`, as before Ph4b. An `enforce` repository set back to `observe` does the same. A repository Sindri never synced, and a repository with no block on a box with no GitHub connection, both behave as before Ph4b: `shipRelease` opens a ready PR, and `prChampion` runs `gh pr ready` for a typed `--ready`. An `observe` repository whose GitHub sign-in expired, and one removed from the sync list, still open a ready PR and pass `--ready`. An `enforce` repository removed from the sync list still opens a draft. So does one with a mode record that says `enforce` and no connection.
- Needs: the pilot's exit (§9). The owner's answer to open decision 1. For a repository that names a bot: Ph0's Bugbot check on that repository. For a repository whose `brief` is not `optional`: Ph8 and the second pass of §9 item 4.
- Rollback: set `mode: observe`. The next PR opens ready again, as it does today. Drafts and decision history stay. One thing stays too: while Sindri is down a skill can't read the mode, so a new PR opens as a draft. That holds in every repository with no fresh `off` row in the mode record, one that Sindri doesn't sync included.

### Ph5 Skills: find the existing owner

**Being built in draft PR 5288** (branch `proof5222/05-dup-owner`, read at `52e327a288`, from outside the team). Nobody else starts Ph5.

What PR 5179 left open, and what PR 5288 builds of it:

- The scan runs for every diff with non-test source lines, tiny ones included. Its answer has a state per failure: `stale`, `uncovered`, and a reason code for not indexed, tool error, timeout and malformed output.
- A blocking duplicate stays open until it has a `reuse` or `intentional` disposition. `owner-checks.sh` fills the dispositions from the review state file: a `rejected` finding with a reason is `intentional`, and a `fixed` one is `reuse`.
- `deps-check.sh` runs the base branch's dependency checker from an export of the base, and reads the PR's tree as data. So a PR can't change its own checker.
- `review-proof-gates.md` gains a fifth question, guard coverage.
- Tests there: `skills/review/scripts/review-scripts.test.sh` covers the stale, uncovered and unavailable states (the issue's DuplicateScanUnavailable), the dispositions and the import cycle case. OwnerAndCallerCoverage is open: item 4 below.

Open work after PR 5288. Each line is a difference from this spec, to settle in that PR or in a follow-up:

1. **It blocks as soon as it merges.** A duplicate, a failed dependency check, and a scan that did not answer while no lens recorded a search are blocking findings in every repository. This spec logs first (§4 rule 2) and holds only where the base branch's `readiness` block turned the gate on. Open decision 14.
2. **It always runs the catalog entry `check-deps`** of the base branch. This spec names the command in `readiness.boundaryCommand` (§3.6), so a repository picks its own entry or none.
3. **The author alone can make a duplicate `intentional`**, with any reason. This spec wants a reviewer who is not the author to agree (§3.3 rule 9). Open decision 13.
4. **It does not record each owner and caller it found.** The receipt needs them for OwnerAndCallerCoverage.
5. **A dependency check that could not run is a finding of severity `issue`**, which does not block. This spec holds on it with `boundary.unknown` when the block names a command.
6. The receipt's `duplicates` and `boundary` fields (§3.3) wait for Ph3. Ph3 maps the script's states to them one to one.

`review-proof-gates.md` stays the owner of the rules. PR 5361 moved the overlapping table of `review-prevention.md` into it and deleted that file. One file holds the rules, so Ph5 has nothing to split.

- Needs: nothing to build. A repository with no index gets `notIndexed`, and `duplicates.notIndexed` decides (§3.6).
- Rollback: set `duplicates.notIndexed: pass` and `boundaryCommand: null`. The report stays.

### Ph6 Skills: run the application's regression checks

**Being built in draft PR 5293** (branch `proof5222/06-regression-contract`, read at `980a3ae829`, stacked on PR 5288). Nobody else starts Ph6.

Built there, and this spec takes it as written:

- `evidence-select.sh check` says whether a pack proves one exact head. It holds on a short or other head, another base, a FAIL verdict, a pack with no evidence file, a missing or empty attachment, and a required suite that is missing, failed, has no head or ran on another head. `pick` still only locates.
- `pack.json` gains `base` (the merge base, a full sha), `preconditions` (services, the actor's role and seed, fixtures with expected and observed rows, reviewer access) and `regression` rows.
- A `regression` row has a suite, its kinds, the entry (`route` or `helper`), the head and the status. The eight kinds are the issue's tests: PersistedSave, PartialWriteAndFlag (two kinds), old client against new server and the reverse, cancel, query count and a removed guard. A row through a helper does not count for a kind.
- A pack is tied to the head and the merge base. Those two commits fix the diff, so this replaces "the whole-diff digest matches" from revision 2 of this spec.
- `verify-web` records the preconditions before its first journey.

Open work after PR 5293. Each line is a difference from this spec:

1. **It blocks as soon as it merges**, in every repository: `/review` adds a blocking finding `evidence-<first reason>`. This spec logs first and holds only in `enforce` mode. Open decision 14, as for Ph5.
2. **Every suite is required for every PR.** `/review` requires each catalog entry with `regression` in its `terms`. This spec names suites per path in `readiness.regression[]` with a `when` list and a time budget (§3.6). Open decision 15.
3. **Each kind is required by the type of diff, in every repository.** A diff that writes to a store needs `persisted-save` and `partial-write` rows, even when the application has no such tests. Open decision 15 covers it.
4. **An incomplete pack blocks and a missing pack does not.** Only `verify-web` writes `preconditions`. A pack from `verify-ios`, `verify-desktop` or `ui-evidence` holds with `no-preconditions`, while a PR with no pack gets no finding. A repository with no service or no fixture always holds with `no-services` or `no-fixtures`. Open decision 16.
5. **Nobody runs the suites.** A regression row is the producer's own word: suite, head and status, with no exit code and no log. `/review` should not run a PR's code. So the author's side runs them: one shared script runs the catalog command at the head and writes the row with its exit code and its log tail. The verify skills and `prChampion` call it.
6. **A `suite-*` reason is a blocking finding there.** Once Ph3 writes the receipt's `regression` rows, `/review` puts it in the row and files no finding for it (§3.3 rule 10).
7. The other reason codes are the script's own (`stale-head`, `fixture-empty`). Ph8 maps them to this spec's `proof.*` reasons (§3.2). No skill reads the script's codes as a readiness decision.
8. `preconditions` has no field for the feature flags that were on. The `flag-off` kind covers the off state only.

- Needs: Ph5 (PR 5288). The application owns the fixtures in the issue's "Which repo owns the check" table. The toolkit refuses a missing one. It does not write them.
- Rollback: empty the `regression` list and run the full configured suite.

### Ph7 Packets: freeze the brief

**Being built in draft PR 5294** (branch `proof5222/07-linear-scope`, read at `c605712488`). Nobody else starts Ph7.

Built there, and this spec takes it as written (§3.4): the optional `scope.json`, the schema rule `PKT-SCP-007`, the lineage rule `PKT-SCP-008`, a public `ScopingChecks.ScopeDigest`, and a packet hash that covers the file only when it exists. An approval time is a full RFC 3339 time with an offset. `specToProvenPR` gives each accepted outcome a `REQ-<n>` id, an owner in the code and a planned proof. Revision 2 of this spec typed `sources.json` under a new schema version. PR 5294's optional file is the better cut: no old packet changes its hash.

Open work after PR 5294:

1. **The approval is a field an agent writes.** `PKT-SCP-008` passes when `approval` has any `by` text and a well-formed time. This spec counts an approval only with a ledger event from a human (§3.4). Ph8 adds that check in Sindri. `aw-packets` keeps the shape check. Open decision 13 covers the same rule for dispositions, and open decision 17 this one.
2. **One source, one revision.** `source` is a system and a project. The file keeps no text digest of what was read, and no document or milestone. Ph8 adds `original.sources` (§3.4).
3. **No link between two freezes** of one brief, apart from the equal `original.digest`. Sindri records the first one (§3.4).
4. Moved to position 08 by PR 5294's own description: the line packets' reference to the effective digest.

- Tests there: the original survives an amendment, and an edit to a frozen brief fails `verify`. Add in Sindri (Ph8): an amendment with no approval event leaves its items `missing` with the reason `scope.unapproved`.
- Needs: open decision 6 (how Sindri reads the Linear original).
- Rollback: leave `scope.json` out. Every packet without it keeps its hash.

### Ph8 Packets and Sindri: proof per requirement

**The packet half is being built in draft PR 5301** (branch `proof5222/08-proof-per-requirement`, read at `8ed836ad14`, stacked on PR 5294). Nobody else starts it. It adds the check `PKT-PRF-009`: an evidence ref whose path starts `app-run/` or `evidence/` must name a file of the pack, and the file's bytes must hash to the ref's `sha256`. It refuses any other spelling of such a path (`./`, `..`, another case, an absolute path, a backslash), so no spelling skips the hash. It agrees with this spec. The packet half needs Ph7 only. It does not wait for Ph2. The Sindri half (`ProjectProofReader` and what follows) does.

**The reader of the Sindri half is being built in draft PR 5354** (branch `proof5222/08b-project-proof-reader`, plan position 08b, read at `aad393ecd7`, stacked on the branch of position 02). Nobody else starts it. It adds `ProjectProofReader` and the coverage per requirement, over two new ports for the brief and the proof. Not started: the file adapters of those ports, the host registration and the rest of the changes below.

**The rule PR 5301 leaves to Sindri.** `PKT-PRF-009` passes a ref that points outside the pack and only counts it. So `ProjectProofReader` resolves every such ref itself and compares the hash of what it finds with the ref's `sha256`. A ref it can't resolve, or whose hash differs, is `proof.inaccessible`. It is never `verified`.

- Changes: the evidence fields of §3.4, shared validate-and-freeze checks, `ProjectProofReader`, `CheckProvenanceService` stops a database fixture of unknown provenance, `ui-evidence` checks viewer access.
- What PR 5293 and PR 5294 force on this phase:
  1. `ProjectProofReader` computes the scope digest with `ScopingChecks.ScopeDigest`. It writes no second digest.
  2. Each acceptance item gains a `requirements` list of `scope.json` ids. An item that names none proves no requirement.
  3. The line packets carry the effective digest (moved here from Ph7).
  4. Sindri checks every `approval` in `scope.json` against a `review.approval.recorded` event that names the digest it approves.
  5. The optional `original.sources` list, and the first-seen `original.digest` per project.
  6. One evidence shape. The proof bundle's evidence entry takes PR 5293's `preconditions` and `regression` fields as they are. Ph8 does not define a second set of names.
  7. The mapping from `evidence-select.sh check` reasons to `proof.missing`, `proof.stale` and `proof.inaccessible`. The `suite-*` reasons are not in it: they go to the receipt's `regression` rows (§3.3 rule 10).
- Tests: MissingSiblingCoverage, EvidencePreconditions, FreezeMatchesValidation, the empty-fixture screenshot rejection. Add: `elsewhere`, a deferral and an amendment with no approval event are each `missing` and hold with `scope.unapproved`, owner `owner`. A second freeze with another `original.digest` holds with `scope.changed`. A proof packet that passes `PKT-PRF-009` with one ref outside the pack, where that ref's target is gone: the requirement is `proof.inaccessible`.
- Needs: the packet half needs Ph7. The Sindri half needs Ph2, Ph6 and Ph7.
- Rollback: the old schema stays readable. Proof of an unsupported version holds.

### Ph9 Sindri: group confirmed corrections

**Being built in draft PR 5322** (branch `proof5222/09-private-corrections`, read at `86e83fbeaf`, from outside the team). Nobody else starts Ph9.

Built there, and this spec takes it as written:

- `CorrectionGroups` nominates a correction after two confirmed fixes from independent work (issue 5222, PR 9). A retry, a repeated comment, a false positive and a failed reply add no support.
- An accepted tradeoff counts against the correction. One on each side gives the route `Inspect`, not a nomination.
- `CorrectionIngest` saves through the existing proposal store and moves its cursor last, so a crash replays the page. A rejected proposal is never saved again.
- An outcome holds opaque refs and labels, never the text of a finding.
- The `steering-miner` graph reports what it read per agent, what it cut and what it dropped.
- Tests there: ConfirmedCorrectionOnly, ReplayAfterSave, SteeringMinerRunTests (a truncated batch, an injected command, a missing provider).

It is a separate pass, where revision 4 of this spec put a second input on `EvolutionService.Save`. The pass is the better cut: `Save` parses a model's output, and these outcomes need no model. `EvolutionService.Run` calls it.

Open work after PR 5322. Nothing calls the pass yet: it has no reader of outcomes and no stored cursor. Each line is a difference from this spec, with this spec's default:

1. **It counts support inside one page only.** The failing case: a fix confirmed on Monday and the same fix confirmed on Thursday land in two pages. Each page has one, so each waits, and the cursor passes both. Default: support counts over every stored outcome. The page bounds only the new work.
2. **The first sighting of a finding wins.** The failing case: a finding is `Unresolved` at a head, and its fix is confirmed later at the same head. The second outcome is dropped. An accepted tradeoff that arrives second is lost too, so a contradicted correction can be nominated. Default: the latest outcome per finding and head wins.
3. **An `Inspect` group is counted and not kept.** The cursor moves past it, and nobody can find it again. Default: it stays in the stored outcomes, and the pass returns it each time until a person settles it.
4. **An outcome needs fields no file has**: a sequence number, a lineage, a target, a title and a `SourceRef` (`transcript:<id>#<turn>`). Default: the review state file stays the record (§3). `addressReview` writes the target and the title per finding, after it verified the final head. It also writes its own transcript id and turn. The reader adds the lineage and the number.
5. **The shadow file is not an input.** Default: a disagreement of Ph4a that the lane lead gave a verdict (§9 item 3) becomes an outcome too.
6. **The title is free text and no leak gate reads it at the save.** It stays on the box. Ph11 runs the gate (§4) on it before any provider sees it.

- Tests to add: the same correction in two pages nominates once. An outcome that changes at one head counts by its latest value. An `Inspect` group is still listed after the cursor moved.
- Needs: Ph4a, and Ph3 for the receipt the outcomes come from.
- Rollback: stop the intake. Rejection history stays.

### Ph11 Sindri: propose tested simplifications

- Changes: the template `review-learning-v1`, started by hand, with an optional weekly schedule (issue 5222, PR 11). `SkillProposer` prefers a deterministic check in one shared helper, and needs a synthetic failing example, a legitimate counterexample, an owner and a retirement condition. It evaluates with the Claude evals the repository has. The leak gate (§4) holds a draft that fails it.
- Tests: SkillProposerRunTests (a private draft can't publish, install, edit a live workflow or send raw evidence to a provider).
- Needs: Ph9.
- Rollback: pause the graph. Cancel open drafts.

### Ph10 Evals: compare all four providers

- Changes: provider adapters in `scripts/skill-evals.sh` beside the Claude path, each with stub tools, a temp home and denied external writes. A frozen evaluation plan before any draft. A paired matrix: baseline and candidate, the same held-out cases, three repeats per provider (issue 5222, PR 10).
- Tests: LineageIsolation, PairedProviderMatrix (all 240 cells for ten cases, or the script refuses the run before launch).
- Needs: Ph9. Any paid run needs the owner's number (open decision 7).
- Rollback: pin the prior rule. Keep the failed fixture.

### Ph12 Sindri: retire unused rules

- Changes: the template `toolkit-maintenance-v1`. The rollout column on `proposals` tracks canary, adoption and retirement. One deletion per proposal, one opted-in repository first (issue 5222, PR 12).
- Tests: CanaryRetirement. An optional pack or a dynamic caller that could still use the target holds the deletion.
- Needs: Ph10, Ph11. Only this phase needs the full matrix.
- Rollback: restore the pinned revision and rerun its fixture.

### Ph13 Board: connect intake and delivery

**Being built in draft PR 5335** (branch `proof5222/13-board-brief`, plan position 13, read at `10a9d8095b`, stacked on PR 5301, from outside the team). Nobody else starts Ph13. The project and plan templates there need the effective brief digest. A later project stage stops when the digest changed. A plan run stops when the card already has a PR. It creates no draft, so open decision 5 stays open.

Open work after PR 5335. Each line is a difference from this spec. Default: the rules below stay, and the outside session closes the four gaps. It is part of open decision 18.

1. **A `board-pr-follow-up` run carries no brief digest.** The failing case: an amendment drops REQ-3 after the draft opened, and a follow-up run still proposes a fix for a review comment about REQ-3.
2. **A plan run does not compare the digest again after the owner's answer.** It rereads the card only. The failing case: an amendment is approved while the question waits, the owner answers "build", and the run builds the old brief.
3. **It finds an open draft only through the card's bound PR**, not by head branch and marker (§5). The failing case: a draft opens and nobody bound it to the card yet. A repeated event builds again.
4. **Nothing checks the digests the caller sends** against the frozen packet or an approval. The failing case: a caller sends the new digest as `priorScopeDigest` too, and a stage that nobody approved again goes on.

One limit is the same in both. Two plan runs that start at one card version, before any draft exists, both build. PR 5335 says to start one run per card at a time until position 14 (Ph14) dedupes the events.

- Changes: the three board templates on main carry the effective brief digest where they carry `trigger.payload.revision` today. A changed digest pauses the run. Draft creation depends on open decision 5.
- Tests: resume after draft creation, where a repeated card event finds the existing draft, also when the card has no bound PR. A new scope hash pauses the run in all three templates, and a plan run that waits for its answer too. A digest that no frozen packet has is refused.
- Needs: Ph7, Ph8.
- Rollback: pause new card starts. Linked drafts stay.

### Ph14 Board: recheck from the card

- Changes: the card as a trigger and as an input (`cardId`, `cardVersion`, `cardReadAtSeq` and the projector rule of §3.5), an opt-in recheck template, the card chip (§6.7), the `review-hold` Needs-you rows (§6.6), one build per card version: a second event before a draft exists joins the open run. No GitHub write.
- Tests: PauseWhileViewsLag (expected: `card.unknown`, then `card.paused`), NoImplicitApproval, HandoffHasNoExternalWrites. Add: a pause appended after the card read gives a `card.paused` row, never ready. A paused card raises no Needs-you row. Two events for one card version, before any draft exists, start one build.
- Needs: Ph2b, Ph8, Ph13, the board view PR of issue 4916, and the boards PR that writes `board.card.flags.set`.
- Rollback: pause the template. Hide the chip and the rows. Decisions stay.

### Ph15 Board: audit sibling PRs together

- Changes: the template `project-audit-v1`. After each sibling merge it joins the approved requirements, the merge shas, the owners and the proof by project revision. The project card shows the five states of §3.4 apart.
- Tests: three requirements over two green PRs. Hold when one is missing or two callers enforce conflicting rules. Reopen on a revert.
- Needs: Ph14.
- Rollback: pause the audits. Per-PR proof stays.

### Ph16 Skills: identify the deployed revision

- Changes: `landAndDeploy` reads deploy receipts from the sources named in local config (§4) and maps a squash commit to a build digest, an environment and a flag cohort. Review-ready, merged, deployed and verified are four separate facts. No deploy credential enters a workflow. Aligns with `#5512` PR 4 (`canary`/`landAndDeploy` Buildkite MCP + K8s pod restart delta + `--schedule +3h`).
- Tests: reject staging, an earlier production artifact, a partial rollout outside the cohort and a reverted release. Accept a verified squash mapping.
- Needs: nothing from the board.
- Rollback: turn the reader off. Outcomes read `unknown`.

### Ph17 Sindri: verify the production outcome

- Changes: the template `production-verification-v1` (converged with stock template `post-deploy-verify-v1`, `#5514` PR 1/4 & `#5520`, and `#5267`). It uses durable Temporal `schedule_once` timers (`+10m` and `+3h`, overridable per service) plus `invariant_gate` over `canary`'s allowlisted read-only probes (Buildkite, K8s, Grafana, Postgres, synthetics). Per requirement it pins the metric, threshold, minimum sample, window and owner before release. A breach opens one `ask_owner` escalation with the evidence and a rollback command.
- Tests: a healthy deploy with a failing business invariant, an empty sample, a delayed event, a rollback, and daemon restart across `+10m`/`+3h` timers. Only enough passing observations close the card.
- Needs: Ph15, Ph16, `#5514` PR 1 (`schedule_once`, `invariant_gate`).
- Rollback: pause the probes. Show the last verified observation.

### Ph18 Performance sweep

Ph2b already measured the cell. This sweep measures the rest in the running app: the card chip, the Needs-you rows, the project line. Exit: p95 inside each budget of §6.9. A miss keeps the phase open until a fix lands or the owner accepts that number in writing.

### Ph19 Bug sweep

Exercise push races, partial reads, lost responses, paused cards, rollback, replay and rejected learning proposals. Exit: each case of that list ran in the app, with its expected and its observed result written down. No open finding gives an unsafe "ready", loses an event or writes to GitHub. Any other open finding has an issue. One case that did not run, or one such finding, keeps the phase open.

## 8. Parallel plan

**Hold: nobody on this team starts any position until the owner answers open decision 18.** An outside session is building the issue's positions as draft PRs: 01 (PR 5321), 05 (PR 5288), 06 (PR 5293, stacked on PR 5288), 07 (PR 5294), the packet half of 08 (PR 5301, stacked on PR 5294), the proof reader of 08's Sindri half (PR 5354, stacked on the branch of 02), 09 (PR 5322) and 13 (PR 5335, stacked on PR 5301). It has also started 02, with a branch and no PR yet. So the first phases with no draft and no branch are Ph1a, Ph2b and Ph3. The plan below is the order and the dependencies for whoever builds each phase. It assigns nothing.

| Phase | State on 2026-12-17 |
|---|---|
| Ph1a | no draft. Position 01's PR leaves the display reads alone |
| Ph1b | the reading is being built in draft PR 5321. Its open work (§7) has no draft |
| Ph2 | started from outside: branch `proof5222/02-readiness-decision`, the pure decision without its service, no PR |
| Ph5 | being built in draft PR 5288 |
| Ph6 | being built in draft PR 5293, stacked on PR 5288 |
| Ph7 | being built in draft PR 5294 |
| Ph8, the packet half | being built in draft PR 5301, stacked on PR 5294 |
| Ph8, the Sindri half | the reader and the coverage are being built in draft PR 5354, stacked on the branch of position 02. Its file adapters, its host registration and the rest of the Sindri half are not started, held for open decision 18 |
| Ph9 | being built in draft PR 5322. Its open work (§7) has no draft |
| Ph13 | being built in draft PR 5335, stacked on PR 5301 |
| every other phase | not started, held for open decision 18 |

Five tracks run side by side. A track lists its phases in merge order. Two phases of one track can build together when neither needs the other: Ph0 and Ph16, Ph1a and Ph2, Ph6 and Ph3, Ph11 and Ph10.

| Track | Code | Phases in order |
|---|---|---|
| A | `src/Forge`, `src/Sindri` | Ph1b (draft PR 5321), Ph1a, Ph2, Ph2b, Ph14, Ph15 |
| B | `skills/` | Ph5 (draft PR 5288), Ph6 (draft PR 5293), Ph3, Ph4a, Ph4b |
| C | `src/Packets` | Ph7 (draft PR 5294), Ph8, Ph13 (draft PR 5335) |
| D | learning | Ph9 (draft PR 5322), Ph11, Ph10, Ph12 |
| E | pilot, production, sweeps | Ph0, Ph16, Ph17, Ph18, Ph19 |

```mermaid
flowchart LR
  P0[Ph0] -. a repository that names a bot .-> P4b[Ph4b]
  P1a[Ph1a]
  P1b[Ph1b] --> P2[Ph2] --> P2b[Ph2b]
  P5[Ph5] --> P6[Ph6]
  P5 --> P3[Ph3]
  P2b --> P4a[Ph4a]
  P3 --> P4a
  P4a --> PILOT([pilot])
  PILOT --> P4b
  P8 -. a repository that needs a brief .-> P4b
  P2 --> P8[Ph8]
  P6 --> P8
  P7[Ph7] --> P8
  P8 --> P13[Ph13]
  P3 --> P9
  P4a --> P9[Ph9] --> P11[Ph11]
  P9 --> P10[Ph10]
  P10 --> P12[Ph12]
  P11 --> P12
  P2b --> P14[Ph14]
  P13 --> P14 --> P15[Ph15]
  P16[Ph16] --> P17[Ph17]
  P15 --> P17
  P12 --> P18[Ph18]
  P17 --> P18 --> P19[Ph19]
```

Three notes on the graph. Ph1a blocks no phase: it fixes the display reads, and no decision uses them. Ph2 ships the rate-limit gate and the discovery read with the writer, so no phase sends a GitHub request without the gate. Ph13 no longer waits for PR 5209, which merged.

What can build at the same time, once the hold lifts:

| Wave | Building together | Waits for |
|---|---|---|
| 1 | Ph0's baseline script, Ph1b (draft PR 5321), Ph5 (draft PR 5288), Ph7 (draft PR 5294), Ph16 | nothing. Ph0's Bugbot check waits for a repository with Bugbot (open decision 11). Ph7 goes on with the default of open decision 6 |
| 2 | Ph1a, Ph6 (draft PR 5293), Ph3 | Ph1a waits for PR 5321, since both edit `GitHubApi.cs`. Ph6 waits for Ph5. Ph3 waits for Ph5 and the session-id table |
| 3 | Ph2 | Ph1b |
| 4 | Ph2b, Ph8 | Ph2. Ph8's Sindri half also waits for Ph6 and Ph7. Its packet half (draft PR 5301) waits for Ph7 only and can land from wave 2 |
| 5 | Ph4a | Ph2b, Ph3 |
| | **The v1 line. The pilot starts here.** | |
| 6 | Ph9 (draft PR 5322), Ph13 (draft PR 5335) | Ph9's open work waits for Ph3 and Ph4a. PR 5322 itself can land earlier, since nothing calls it. Ph13 waits for Ph8 |
| 7 | Ph11, Ph10 (adapters, no paid run), Ph14, Ph4b | Ph9. Ph14 waits for Ph13 and the two boards PRs. Ph4b: the pilot's exit (§9). The owner's answer to open decision 1. For a repository that names a bot: Ph0's Bugbot check on that repository. For a repository whose `brief` is not `optional`: Ph8 and the second pass of §9 item 4. |
| 8 | Ph12, Ph15 | Ph10's matrix (open decision 7), Ph11, Ph14 |
| 9 | Ph17 | Ph15, Ph16 |
| 10 | Ph18, then Ph19 | everything |

**The v1 line.** Ph0's baseline script, Ph1a, Ph1b, Ph2, Ph2b, Ph5, the session-id table, Ph3, Ph4a and the pilot are the first useful version. Ph6 and Ph8 build in waves 2 and 4, and the line does not wait for them: the pilot's block names no regression suite and has `brief: optional`. At the line no skill changes what it does, with two exceptions that this plan does not control: draft PR 5288 and draft PR 5293 block in `/review` from their merge, as drafted, until decisions 14 to 16 are settled in them. The owner sees one decision per PR in the app, with its reasons, and one table of where it disagrees with the skills' own gates. The owner decides about Ph4b from that table. It is safe to stop there. Everything after the line is a second milestone with its own go.

Wave 1 has no shared file between its phases. Ph5 and Ph6 touch `skills/review/SKILL.md` in a stack, in that order. Ph2 is the one narrow point: three tracks wait for it, so it gets the first free builder and the first review slot.

Files two phases both touch, and the order: `skills/prChampion/SKILL.md` (Ph4a then Ph4b), `skills/addressReview/SKILL.md` (Ph3 then Ph9), `skills/review/SKILL.md` (Ph5, then Ph6 and Ph3), `GraphTemplates.cs` (Ph11, Ph12, Ph14, Ph15, Ph17, each one line).

## 9. Pilot and exit

1. **Wave 1, Ph0.** The baseline count starts. The Bugbot check waits for a repository where Bugbot runs (§7, open decision 11).
2. **The pilot starts when Ph4a and Ph2b have both merged.** It shadows 20 eligible PRs in a row on one Mac, in `observe` mode, with `brief: optional` (issue 5222: 20 consecutive PRs). It compares the decision with `prChampion`'s four gates, which need no proof bundle. A PR is eligible when it was opened after Ph4a merged, has a frozen receipt, and has one current decision at its final head. A PR that merged or closed without those is not skipped in silence: the report counts it apart, with the reason.
3. **Who reads it.** The skills lane lead runs `shadow-report.sh` and gives each disagreement a verdict: the old gates were wrong, the decision was wrong, or the fixture was. The owner gets that one table. One unsafe "ready" stops the pilot (issue 5222).
4. **A second, shorter pass after Ph8** shadows 5 PRs that have a frozen brief, for the `proof.*` and `scope.*` reasons (agent default).
5. Twenty PRs show the thing runs. They don't show it is safe. Enforcement needs its own owner decision (open decision 1).
6. **Targets.** Zero unsafe passes is the only target with a meaning on day one. The two percentage targets of the issue (under 10% false holds, 25% fewer repeats) apply only once Ph0's script has four weeks of counts to compare with. Until then the report gives the raw counts. The baseline is the pilot repository's own, so the targets apply to that repository only. The owner decides after the pilot whether they carry over to other repositories.
7. **The one-box limit.** A receipt and a proof bundle live under `$AW_STATE_DIR` on the box that wrote them. A review run on another box, or in a sandbox that can't write there, reads as `review.missing` on the pilot Mac. The pilot runs reviews on the pilot Mac only.
8. If the pilot fails: stop the coordinator, remove the block from each base branch, keep the evidence.

## 10. Proof

| Row | Check | Verifies |
|---|---|---|
| TP-1 | 150 threads over two pages with one open at position 130: the observation lists its root id | REQ-2, Ph1b |
| TP-2 | A 502, a GraphQL partial answer, a repeated cursor and a page cap each give `incomplete`. A real empty page gives `complete` with zero | REQ-2, Ph1b |
| TP-3 | The base tip moves between the two digest reads: `moved`, zero mutations | REQ-2, Ph1b |
| TP-34 | The collector reads the threads, a reviewer opens one, and it reads the checks. The head is the same: `moved`, not a complete reading with 0 open threads | REQ-2, Ph1b |
| TP-4 | A check from another app with the required context's name does not satisfy it. One failed required read gives `unknown` | REQ-5, Ph1b |
| TP-5 | The same fixture through four provider wrappers: identical sorted reasons, zero writes | REQ-1, Ph4a |
| TP-6 | A clean Bugbot review on A and a push of B: `bot.stale`. A lookalike login or an edited body: `bot.unverified`. A later comment from the bot: `bot.adverse`. The fixtures are synthetic until Ph0 saves real ones | REQ-5, Ph2 |
| TP-7 | A dismissed review, a deleted artifact and a changed policy on one head each make a stored `ready` not `current` | REQ-3, Ph2 |
| TP-8 | A receipt whose reviewer session is in the author record: `review.self`. No session id: `review.unverified`, owner `agent`. No author record: `review.author.unknown`, owner `owner` | REQ-4, Ph3 |
| TP-9 | A lockfile-only push and a re-indent each change `diffDigest`, and the receipt is `review.stale` | REQ-3, REQ-4, Ph3 |
| TP-10 | Every hold in every fixture has a code, a source, an owner, an `action` and a next sentence from the table | REQ-6, Ph2 |
| TP-29 | A proof packet passes `PKT-PRF-009` with one ref outside the pack, and that ref's target is gone or hashes differently: the requirement is `proof.inaccessible`, not `verified` | REQ-7, Ph8 |
| TP-11 | Three requirements: one proven, one on a sibling, one omitted. The project is incomplete | REQ-7, Ph8 |
| TP-12 | Two deliveries and a manual recheck during one collection: one decision per slot, and at most one reread | REQ-8, Ph2 |
| TP-13 | Worker 1 takes slot 1 with `requested` and collects. Worker 2 takes slot 2 with its own `requested`. Worker 1's `decided` at slot 2 is refused. Worker 2's `decided` lands at slot 3 | REQ-8, Ph2 |
| TP-14 | A session answer and a timeout default leave the hold in place. An amendment with no human approval event counts for nothing | REQ-7, REQ-12, Ph14 |
| TP-15 | A ready decision emits zero GitHub mutations. No readiness type can name `IForge` | REQ-12, Ph1b |
| TP-16 | Two independent confirmed fixes nominate one candidate, in one page or in two. Repeats and false positives don't | REQ-9, Ph9 |
| TP-17 | A private draft can't publish, install or edit a live workflow | REQ-9, REQ-12, Ph11 |
| TP-18 | A repeated card event after draft creation finds the same draft. Two events at one card version before any draft exists start one build (Ph14). A pause after the card read gives `card.paused` | REQ-10, Ph13, Ph14 |
| TP-19 | A healthy deploy with a failing business invariant keeps the card open | REQ-11, Ph17 |
| TP-20 | A PR that edits the `readiness` block is decided under the base's policy and holds with `policy.changed` | REQ-3, Ph2 |
| TP-21 | A lane session that can read the per-start token runs `sindri review approve <digest>`: refused with `SND-AUTH-002`, no event, and the item stays `missing` | REQ-7, REQ-12, Ph2 |
| TP-22 | The branch rules answer 403 and `requiredContexts` names `build`. GitHub requires `build` and `e2e`, and `e2e` has not run: the decision holds with `checks.required.unknown` | REQ-2, REQ-5, Ph2 |
| TP-23 | Serve is down. A checkout parked before the block merged answers nothing: with no mode record the CLI holds with `sindri.unavailable`. So does a record whose `off` row is three weeks old | REQ-1, Ph2 |
| TP-24 | A push at 10:01 to a PR decided ready at 10:00: the row reads "Out of date" by 10:02, not at the next slow poll | REQ-3, Ph2b |
| TP-26 | The owner merges the block into a repository that was off and presses nothing: the mode record says `observe` within 15 min and the open PRs get a decision | REQ-1, Ph2 |
| TP-27 | A 429 during three collections and a restart 30 s into the wait: no request before the named time, no try counted, no Needs-you row | REQ-2, Ph2 |
| TP-28 | Serve is down on an `enforce` repository: `shipRelease` gets `sindri.unavailable` from `sindri review policy` and opens a draft | REQ-12, Ph4b |
| TP-25 | Twelve checks finish over four minutes and three collections in a row are `moved`: no retry stop and no Needs-you row | REQ-2, Ph2b |
| TP-30 | No brief, and a suite named for `src/api/**`. A PR touches `src/api` and the suite failed, never ran or left a row nobody can read: the decision holds with `regression.failed`, `regression.missing` or `regression.unknown` | REQ-2, REQ-6, Ph2, Ph3 |
| TP-31 | An agent writes an amendment that drops REQ-3 and nobody approved it: the decision holds with `scope.unapproved`, owner `owner`. From Ph14 the person has one Needs-you row | REQ-6, REQ-7, Ph8 |
| TP-32 | `shipRelease` in an `observe` repository opens a ready PR, before and after a rollback from `enforce` | REQ-12, Ph4b |
| TP-36 | Serve is up. A repository Sindri never synced, and one with no row on a box with no GitHub connection: the policy query answers `off`, and `shipRelease` and a typed `--ready` work as before Ph4b. An `enforce` repository removed from the sync list, and one with no connection: an error and a draft, also with a row three weeks old. The same two with a record that says `observe`: `observe`, and a ready PR | REQ-12, Ph2, Ph4b |
| TP-33 | Each reason code alone, and each pair of one wait and one `unknown`, matches one state of §6.2 | REQ-6, Ph2b |
| TP-35 | A PR past the page limit fails three times: the decision holds with `observation.stopped`, the cell says "Stopped checking", the panel says "Stopped after 3 tries" with the cause and no retry time, and the same reason raises one Needs-you row. A person's Recheck starts again at 0 tries | REQ-2, REQ-6, Ph2, Ph2b, Ph14 |

TP-13 follows a model check. `ReadinessFence.tla` passes for the shared key chain and fails for a key per event. The file is not on main and not in this PR. It is a working file on the author's box, in two versions. The first is `$AW_DIR/plans/pr-readiness-r1/tla/ReadinessFence.tla`. The second, which adds the dirty flag and the projector's pause rule, is in that lane's scratch folder (`r2-arch/tla/`). So a reader of this PR can't rerun it.

## 11. Not verified

No file in the tree settles these. Each is a risk to the phase named.

- What Bugbot writes when a commit is clean, and whether it reviews a draft at all (Ph0 answers it, for Ph2 and Ph4b).
- What the poll's one GraphQL query costs against GitHub's GraphQL limit, which is counted in points and apart from the REST limit (Ph1b).
- Whether the pilot's token can read the two sources of required checks. Draft PR 5321 takes them from the base branch's answer and from `/rules/branches/<branch>`, and says the first needs no admin right. Both list a context that has not reported yet. A run with the pilot's token settles it (Ph1b).
- Whether GitHub's check-run and status reads change their ETag on every change the check hash covers (Ph1b). The thread and review facts no longer depend on an ETag: they come from the GraphQL read on every tick.
- Whether Linear returns a revision for a project description, a document and a milestone (Ph7).
- Whether Codex, Cursor and Antigravity can each run an eval case headless with stub tools, and what 240 runs cost (Ph10).
- Where each of the four providers gives a skill its session id. This is Ph3's entry gate.
- Where the scoping kind's meaning checks live now (Ph7). The comment names `ScopePacketChecks`. No such class is under `src/Sindri`.
- Whether the repository has a PR size limit that Ph2 passes. The split in §7 covers it either way.
- Which views table the project row lives in (Ph15, Ph17).

## 12. Open decisions for the owner

Work proceeds on the written default of every decision below, with one exception: nobody on this team starts a position until the owner answers decision 18 (§8). Nine carry the tag `agent default`: the agent took the default, and review can change it. Ten carry **default, owner to confirm**: decisions 1, 7, 11 and 13 to 19. Work proceeds on their defaults too, and each names the phase that waits for the owner.

1. **Who may move a PR out of draft once enforcement is on?** (default, owner to confirm) Default: only a person, by typing `--ready`, pressing the button on GitHub, or using "Ready for review" in the Reviews page. Sindri never does it by itself. The other option lets a board workflow do it for a card the owner marked "auto". Ph4b waits for the owner's answer.
2. **What if Bugbot ignores drafts?** (`agent default`) Then "stay a draft until Bugbot is clean" can never finish. Ph0 finds out. Recommended: stay in observation and report it. The other option: a skill posts the comment that asks Bugbot to run on the draft. That is a GitHub write and needs the owner's yes.
3. **Does a moved `main` alone make a review and its proof stale?** (`agent default`) Recommended: no. They stay valid while the PR's whole diff is identical, blob for blob, and no conflict exists. Sindri recomputes the decision either way, with 3 requests. The strict option redoes review and proof on every base move, and on this repository `main` moves many times an hour.
4. **When GitHub's required checks can't be read, what happens?** (`agent default`) Default: the decision holds with `checks.required.unknown` and, from Ph14, a Needs-you row, until the GitHub connection can read the branch rules. The `requiredContexts` list adds checks and never stands in for the unread set: a hand-written list can miss a check GitHub requires. The other option lets the list stand in, and accepts that case.
5. **May a board workflow open the draft PR?** (`agent default`) The board templates on main only work locally. Recommended: no new write path. The workflow ends with a local commit and tells the owner, who runs shipRelease. The other option adds a step that runs shipRelease under the push approval the boards design already has.
6. **Where does the original brief come from?** (`agent default`) Recommended: Sindri reads the Linear project, its documents and milestones once, at freeze time, and stores their text digests. When Sindri can't read the original, the owner confirms the text shown before the freeze. The other option is a manual export file.
7. **How much may the four-provider evaluation spend?** (default, owner to confirm) Ten cases are 240 runs, and the cap is $60 a day for Claude alone. Default: no paid run until the owner names a number. That includes pricing one case on each provider. Ph10's adapters can be built and tested with stub tools at no cost. The matrix and Ph12 wait for the number.
8. **Who sets the production sample, window and rollback threshold per requirement?** (`agent default`) Recommended: the requirement's owner writes them into the brief before release, and the freeze refuses a production requirement without them.
9. **Is `aw-meta merge-check` left alone?** (`agent default`) Recommended: yes. It answers "may merge", after a person reviewed. A later change can make it read the same decision.
10. **20 PRs and one check, not 17.** (`agent default`) Recommended: take the split in §7. The other option keeps the issue's 17 and accepts one large Forge PR, a decision writer with no fence until Ph14, and no decision on screen until the board PRs near the end of the plan.
11. **Which repository is the pilot, and where does the Bugbot check run?** (default, owner to confirm) Two asks.
    - **The pilot.** Facts: this repository has no `.agentic-workflow/repo.json` and no `reviewBots`, and its last 60 PRs have owner comments only. So no bot reviews here. Default: this repository, with `mode: observe`, `bot: "none"` and `brief: optional`. It opens many PRs a day, so 20 PRs take days, and it exercises checks, threads, conflicts, the receipt, the fence and the poll. The other pick is a repository where Bugbot already runs.
    - **One repository where Bugbot runs, for Ph0 only.** The check takes about a day and changes no mode there. It runs the day the owner names the repository. Until then the Bugbot rule (§3.2) stays untested outside synthetic fixtures, and every repository that names a bot holds with `policy.unknown`. That includes the owner's work repositories.
12. **Stop at the v1 line?** (`agent default`) Recommended: build to the line in §8, run the pilot, then decide the second milestone with the pilot's table in hand.
13. **Who may set a duplicate finding's disposition?** (default, owner to confirm) Default: the author sets `reuse`. `intentional` needs a reason and counts only after a reviewer who is not the author agrees (§3.3 rule 9). The other option lets the author set both alone, which makes "intentional" a way past the gate. The answer also covers a finding the author rejects as wrong (§3.3 rule 4).
14. **Does the duplicate and dependency gate block as soon as its PR merges?** (default, owner to confirm) Draft PR 5288 blocks in every repository from its merge. This needs the owner's answer before PR 5288 merges: after the merge the default is no longer what runs. Default: as this spec has it. The scan runs and reports everywhere. It holds a PR only where the base branch's `readiness` block is in `enforce` mode. The other option takes PR 5288's behavior and accepts a hold in repositories that never opted in.
15. **Which regression suites does a PR need?** (default, owner to confirm) Draft PR 5293 requires every catalog entry with `regression` in its `terms`, for every PR. The failing case: a one-line docs PR in a repository with three such suites holds three times with `suite-missing`. Default: as this spec has it. The base branch's `readiness.regression[]` names each suite with the paths it guards and a time budget, and a PR needs only the suites whose paths it touches. The same holds for the eight kinds that PR 5293 requires by type of diff. The failing case: a diff that writes to a store, in a repository with no such tests, holds with `kind-missing-persisted-save`. Default: `/review` lists a missing kind as a non-blocking finding, and only the suites of the block hold. The other option takes PR 5293's rule.
16. **What does a pack with no preconditions do?** (default, owner to confirm) In draft PR 5293 a pack without `preconditions` is a blocking finding and a missing pack is nothing. The failing case: an iOS PR with a passing `verify-ios` pack is blocked, and deleting the pack clears it. Default: both are treated alike. Where the policy needs proof, a missing pack and an incomplete one both hold. Elsewhere both are a note, with one exception: a regression suite the policy requires holds with `regression.missing` when no pack holds its row (§3.3 rule 10). A producer may write "none" with a reason for services and fixtures, so a command-line repository can pass. The other option takes PR 5293's rule.
17. **Does an approval written in a packet count?** (default, owner to confirm) Draft PR 5294 accepts `approval {by, at}` with any text. The failing case: an agent drops REQ-3 in an amendment and writes `"by": "owner"` itself, and the brief's lineage passes. Default: the field stays as the record of who and when. It counts only when the ledger holds an approval from a person for that digest (§3.4). The other option trusts the field.
18. **Who builds which positions?** (default, owner to confirm) Default: the outside session keeps 01, 02, 05, 06, 07, the packet half of 08, the proof reader of its Sindri half (08b), 09 and 13 (draft PRs 5321, 5288, 5293, 5294, 5301, 5354, 5322 and 5335, and the branch of 02), the open work of each (for 13 the four gaps listed under Ph13), and any position it opens next. This team builds a position only after the owner assigns it, and starts with the ones that have no draft and no branch: Ph1a, Ph2b, Ph3. The other option hands every position to one side.
19. **Does the reading notice a change made while it runs, and an edited review?** (default, owner to confirm) Draft PR 5321 looks twice at the head and the base tip only, and its review record has no edit time. Two failing cases. A reviewer opens a thread after the collector read the threads, and the answer is "complete, 0 open threads". Somebody edits a Bugbot review into the clean text, and it reads as clean. Default: yes to both. The second look also compares the threads, the reviews, the comments, the checks and `mergeable` (§3.1 rule 1). An edited review is never clean (§3.2). The cost is one more poll digest per reading, 4 requests. The other option takes PR 5321's rule and leaves the gap open until the next poll. Work proceeds on the default, and Ph2 is the phase that acts on the reading.

## 13. Where each number and rule comes from

`owner` rows cite the owner's text. Every other row is an agent default and is open to change in review.

| Where | Number or rule | Source |
|---|---|---|
| top | Three `/autoplan` rounds, no owner read | owner decision (2026-11-11, spec PRs) |
| §3.2 | `verdict` has two values. Unknown holds | owner decision (issue 5222, Contracts and safety 5) |
| §3.2 | Exit 0, 1, 2 | code fact (`planning/API_CONTRACT.md:13`) |
| §3.2 | `--timeout` 120 s | agent default |
| §3.3 rule 5 | A finding that returns after two fixes goes to the owner | owner decision (issue 5222, PR 3) |
| §3.3 rule 3 | A base move with an identical diff keeps the receipt | agent default (open decision 3) |
| §3.3 rule 10 | Three `regression.*` codes and a receipt row per suite, not a blocking finding that holds with `review.open` | agent default (PR review round 1). Draft PR 5293 files a finding only when a pack exists, so a suite that never ran would give none |
| §3.2 | `review.author.unknown` and `scope.unapproved` are codes of their own, with owner `owner` | agent default (PR review round 1) |
| §3.2 | `observation.stopped` is a stored code of its own. `nextOwner` holds the owner's text for six codes | agent default (meta's UX pass on revision 5) |
| §3.1 rule 2 | 30 pages per list | draft PR 5321 (`GitHubObservation.PageLimit`) |
| §3.1 rule 1 | The second look compares the whole poll digest | agent default (open decision 19) |
| §3.3 | The role `author` or `fixer` per line of the author record. An author approval names the `diffDigest` | agent default (PR review round 2) |
| Ph9 | Support counts over all stored outcomes. The latest outcome per finding and head wins. An `Inspect` group stays listed | agent default (against draft PR 5322) |
| §3.5 | Fast poll 60 s, at most 5 PRs. Slow poll 15 min. Once on wake | agent default ("poll with backoff and resume on wake" is issue 5222, Contracts and safety 6) |
| §3.5 | One reread. 3 tries. 120 s per collection. Reruns spread over 60 s. A 2 s wait for the projector at the card read | agent default |
| §3.5 | The slot is ten digits wide | agent default |
| §3.5 | The worked case: 6 profile repositories, 3 taking part, 30 open PRs, 4 merges to `main` an hour | agent default, an assumption |
| §3.5 | The live head of a ready row is compared every 60 s | agent default |
| §3.5 | The discovery read: on start, every 15 min, on opening the Reviews page, at most once a minute per repository | agent default |
| §3.2 | A serve-down `off` is valid for 24 h | agent default |
| §3.5 | Budget 3,000 requests an hour, with a reserve of 200 inside it | agent default |
| §3.5 | GitHub allows 5,000 requests an hour | GitHub's documented limit for a user token |
| §3.6 | No block means off. `brief` defaults to `required`. `bot` is mandatory | agent default (round 1 calls 1 to 3) |
| §3.2 | Approval is a person's act. Serve down answers off only from the mode record | agent default (round 2 calls 1 and 2) |
| §3.2 | With no sync, no connection or no sign-in the policy query answers from the mode record, with no age limit | agent default (PR review round 2) |
| §3.2, §3.3 | A rejected finding needs a reviewer's agreement. The lens's own search clears `uncovered` | agent default (PR review round 2, the walk over the reason table) |
| §3.7 | Two actions by hand | agent default (round 2 call 3) |
| §3.6 | `regression[].budgetSeconds` defaults to 600 | agent default |
| §6.2 | Tones: `attention` for a hold on the person, `neutral` for an agent, `error` only for a failure. "Nothing held" for a non-draft. No observing mark per cell | agent default (meta's UX pass) |
| §6.4 | Column width 150. Cell at most 24 characters. PULL REQUEST column at least 240 px. Columns leave in the order DESIGN DOC, AUTHOR, REQUIRED CHECKS, AGE, CI. Sideways scroll below 424 px. Cell on "Yours" rows only | agent default |
| §6.6 | Which reasons raise a Needs-you row | agent default (owner `owner` in §3.2, with the three exceptions of §6.6) |
| §6.8 | `g k` for Recheck | agent default (round 3) |
| §6.9 | 200 ms, 100 ms, 2 s at p95 | owner decision (issue 5222, Pilot and exit criteria, Performance sweep) |
| Ph1a | 2,000 comments, 50 check pages | code fact (`GitHubApi.cs:48`, `GitHubForge.cs:146`) |
| Ph9 | Two independent confirmed occurrences | owner decision (issue 5222, PR 9) |
| Ph10 | Three repeats per provider, 240 cells for ten cases | owner decision (issue 5222, PR 10) |
| Ph11 | Optional weekly schedule | owner decision (issue 5222, PR 11) |
| Ph12 | One deletion at a time, one opted-in repository first | owner decision (issue 5222, PR 12) |
| §9 | 20 PRs in a row. One unsafe pass stops the pilot. The two percentage targets | owner decision (issue 5222, Pilot and exit criteria) |
| §9 | 5 PRs in the second pass. Four weeks of baseline | agent default |
| §7 | 20 PRs, not 17. Ph11 before Ph10 | agent default (open decision 10) |
