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

Status: draft (skills lane, 2026-12-16). Serves issue 5222, the owner's approved intent: seven initiatives and 17 proposed PRs. This spec does not repeat the issue. It says what the issue leaves open, what it gets wrong against `origin/main` at `2b82d6c256`, and how the work is cut into PRs.

It builds on two changes the issue could not see. PR 5179 merged after the issue was written and added the review proof gates. PR 5209 (the board pipeline templates) is still open. Its tree was read at `9545368faa`.

Reviews before ready: three `/autoplan` rounds, then meta's UX pass on §6. No owner read.

## 0. The one question

Every agent on every provider asks the same thing before it touches a PR's draft flag: **may I ask a person to review this revision?**

Today four places answer it, each with its own rules:

| Place | What it does today | Evidence |
|---|---|---|
| `shipRelease` | Opens a ready PR. It opens a draft only for a user-facing diff with a missing or failed verification pack | `skills/shipRelease/SKILL.md:150-152` |
| `prChampion` | With `--ready` it runs `gh pr ready` in Step 2, before it reads any gate. `shipRelease` always passes `--ready` | `skills/prChampion/SKILL.md:85`, `skills/shipRelease/SKILL.md:156` |
| `specToProvenPR` | Opens a draft and stops for the human | `skills/specToProvenPR/SKILL.md:107` |
| Sindri's Reviews list | Shows CI and "Required" per head from the profile's review block. It never says ready | `src/Sindri/Aw.Sindri.Features/ListReviews/ReviewSummaryReader.cs:12-16` |

A fifth place answers a different question. `aw-meta merge-check` decides "may this merge" from required checks, `APPROVED` and `CLEAN` (`src/Meta/Aw.Meta.Core/Gate/CiGate.cs:15-28`). This spec does not change it. "Ready for review" comes before "may merge", and the two stay separate.

The worked example from the issue, with this spec's terms. A reviewer session checks commit A. The author pushes B. Six checks pass on B. The review receipt, the Bugbot review and the proof bundle still name A. The decision is `hold` with three reasons. The PR stays a draft. Reviews shows the three reasons, each with who acts next. A recheck reads GitHub again. If C arrives while the read pages, Sindri discards the read and writes nothing.

## 1. Goals

- **REQ-1** One read-only command returns the same readiness decision to Claude Code, Codex, Cursor and Antigravity for the same inputs.
- **REQ-2** A read that is incomplete, or that raced a push, never becomes a decision. Unknown holds.
- **REQ-3** A decision names the exact revision: host, repository id, PR, base tip, merge base, head, diff digest, scope digest and policy revision.
- **REQ-4** A review receipt from a fresh session in a separate worktree is required. A self-review or a receipt for another diff holds.
- **REQ-5** Bugbot clears the gate only with an explicit clean review, from the expected account, on the head commit.
- **REQ-6** Every hold has a reason, a source, an owner and a next action.
- **REQ-7** Every accepted requirement of the frozen brief has an owner and proof for the tested revision, or a recorded deferral.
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
| F1 | The thread query reads 100 flags once, so readiness can miss threads | True, in two places with opposite errors. Forge reads every root comment over REST, and a thread past the first 100 flags defaults to unresolved (`GitHubForge.Threads.cs:12`, `:222`). That is a false hold. `prChampion` reads only `reviewThreads(first:100)` (`SKILL.md:104`), so an open thread at position 130 is never seen. That is the unsafe pass | Ph1a fixes Forge. Ph4a removes the skill's own query |
| F2 | "Never forward credentials to a continuation on another host" | Forge already never follows an off-host link (`GitHubApi.cs:62`, `:109-110`). It stops and returns the short list as a success. Page 20 does the same (`:48`) | The bug is silent truncation, not a leaked token. Ph1a turns both into a typed failure |
| F3 | Read checks and statuses at the pinned head | Check runs stop at 50 pages and drop the `More` flag (`GitHubForge.cs:168-171`). A 404 on statuses reads as "no statuses" (`:178-181`). Zero runs is `ChecksState.None`, the same value for "none exist" and "none read" | Ph1a keeps `More`, and Ph1b separates empty from unread |
| F4 | Read required contexts from base policy, rulesets included | Nothing in `src/Forge` reads branch protection or rulesets. Three other "required" notions exist: the profile's review block (`Aw.Sindri.Core/Reviews/RequiredChecks.cs`), `gh pr checks --required` in aw-meta (`Aw.Meta.Core/Github/RequiredCheck.cs`) and the same call in `prChampion`, where a failure becomes `[]` (`SKILL.md:102`) | Ph1b adds the first real read. §3.1 names which "required" the decision uses. Open decision 4 |
| F5 | Record the immutable repository id, merge base, actor id and verified App identity | `ForgeRef` is host, owner, repo and number. `PullSnapshot` has base ref and tip and the head, no merge base and no repository id. `CheckRun.App` is the app's slug. `ForgeThread` has `Author` (a login) and `IsBot`, and no commit for a review | All of these are new fields in Ph1b. None is a rename |
| F6 | The collector samples the target before and after paging | No read does this today. `ForgePullRequests.Get` calls `GetPull` then `ListThreads` and joins them (`ForgePullRequests.cs:29-43`) | As the issue says. The display path stays as it is |

### 2.2 Skills and review receipts

| # | Issue says | Code on main | Consequence |
|---|---|---|---|
| S1 | `prChampion` uses saved success shortcuts | True. `initial_review: done` in its state file skips the review for every later head (`SKILL.md:72`) | Ph4a keys the skip on the receipt, not on a flag |
| S2 | PR 3 records an independent reviewer session in `prepare-diff.sh` | `prepare-diff.sh:39` already computes the base tip and line 118 does not print it. No file records a session. The review state file has `last_reviewed_sha`, `reviewed_diff_id` and `reviewed_at` (`skills/_shared/review-file.md:31-37`) | The receipt is new. Its facts mostly exist. §3.3 |
| S3 | The diff digest identifies the diff | `diff_id` is the patch-id of the filtered diff: lockfiles, snapshots and generated files are left out (`prepare-diff.sh:42-48`, `:72`). A lockfile-only push keeps the same id | The decision key needs a digest of the whole diff. The receipt keeps both. §3.2 |
| S4 | PRs 5 and 6 add owner search, duplicate scan and regression checks | PR 5179 landed the rules: `skills/_shared/review-proof-gates.md` (proof, regression, sprawl, performance), the lens `proof-and-performance.md`, a stricter duplication lens and an `evidence` field per finding. PR 5209 adds `skills/_shared/review-prevention.md` with an overlapping table | Ph5 and Ph6 shrink to what is still open. §7. The two shared files get one owner each |
| S5 | Run the duplicate query for every logic change | `dup-index.sh` runs only when the duplication lens is selected (`skills/review/SKILL.md:207-208`). Exit 3, exit 2 and a timeout all become `unavailable`, and the lens is told not to mention the index | As the issue says. The unknown must reach the receipt |
| S6 | The evidence selector can accept stale evidence | True. A pack whose record names the PR number matches whatever head it ran on (`evidence-select.sh:105-108`) | As the issue says, in Ph6 |
| S7 | `addressReview/SKILL.md:279-310` | PR 5179 moved it down 18 lines. Replies are `:276-306`, the state file is `:308-324` | Cite the step names |

### 2.3 Packets, proposals and templates

| # | Issue says | Code on main | Consequence |
|---|---|---|---|
| P1 | Add stable requirement ids to the scope payload | `acceptance.json` items already have an id and a text that never change, a `supersededBy` and evidence with a commit (`Kinds/Line/AcceptanceItem.cs`, `EvidenceRef.cs`) | The requirement id is the existing item id. Ph7 adds the source identity and the amendments only |
| P2 | Extend `ScopingChecks` | The scoping kind is fifteen fixed files. `brief.md`, `sources.json` and `acceptance.json` are checked for shape only (`docs/csharp/packets.md:130-145`). The code comment sends their meaning to Sindri's `ScopePacketChecks`. No class of that name is under `src/Sindri` | Ph7 adds the first typed schema for `sources.json`. Not verified: where the meaning checks went |
| P3 | Amendments | Only a phase packet has them, and they grant paths (`PhaseAmends.cs`) | A brief amendment is new |
| P4 | "Requires an approved Linear export" | No milestone or project-document read was found under `Aw.Sindri.Core` | A real prerequisite. Open decision 6 |
| P5 | Keep receipts outside the candidate branch | A `review` packet kind exists, with `review.json` checked for shape only, frozen under `$AW_STATE_DIR/packets/<owner>/<name>/<id>/frozen/` (`PacketKinds.cs:100`) | The receipt is a frozen `review` packet. No new store |
| P6 | Deduplicate in the existing proposal store | True as described: target plus normalized title, rejected ones never saved again (`SqliteProposalStore.Save.cs:24-36`) | Reuse as is |
| P7 | The miner consumes corrections | Two miners exist: the `steering-miner` graph and the `aw-evolution.py` worker that `EvolutionService` starts (`EvolutionService.cs:50-66`) | Ph9 adds an input to the existing save path. It adds no third miner |
| P8 | Add Codex, Cursor and Antigravity adapters to `skill-evals.sh` | The script runs `claude plugin eval` only. It has a $60 daily cap. Ten cases are 240 runs | Feasibility and cost are unknown. Open decision 7 |
| P9 | Reuse the board templates | PR 5209's three templates start by hand, work locally and say "Never publish, push, merge ... or mark a PR ready". None opens a draft | Draft creation in Ph13 is a new external write. Open decision 5 |
| P10 | Sample the ledger head, wait, then read the card | PR 5209's `board_card` block does exactly this (`BoardCardBlock.cs`, `Ready`) | Ph14 reuses the block |
| P11 | A session reply or a timeout never clears a hold | `ask_owner` accepts an answer from `session:...` and answers with its default on timeout (`AskOwnerBlock.cs:8-9`). PR 5209 guards it with a code node on `decision.answeredBy` | The decision service applies the same rule itself. It does not trust the graph |
| P12 | A push schedules the read | Sindri has no webhook. `IForge.GetPullDigest` exists and no feature calls it | Ph14 polls. §3.5 |
| P13 | New tables | The ledger is at migration 0025 and views at 0018. The boards spec reserves ledger 0026 and 0027 and views 0019 | Take the next free number at merge |

## 3. Shared contracts

Five records. Each has one writer. All five are data, never instructions: text inside them is untrusted.

| Record | Writer | Stored | Goes stale when |
|---|---|---|---|
| Observation | the Forge collector | not stored whole. Its digest and counts ride in the decision | the base tip, head or any counted item changes. Always before a write |
| Review receipt | `/review`, through `aw-packets freeze --kind review` | `$AW_STATE_DIR/packets/<owner>/<name>/<id>/frozen/` | the whole-diff digest changes |
| Proof bundle | the proof skills, through `aw-packets freeze --kind proof` | the same folder | the whole-diff digest changes, a file's hash differs, or the scope digest changes |
| Readiness decision | `GetReviewReadinessService`, the only one | the ledger event `review.readiness.decided`, and a views row per PR | any key field changes, or a newer generation exists |
| Generation | the same service | the ledger event `review.readiness.requested` | a higher number exists for the repository id and PR |

### 3.1 The observation

`PullObservation` is what one complete read of GitHub saw. The collector is read-only: no mutation, no reply, no reaction.

```text
target       host, repositoryId (GitHub's numeric id), number, baseRef, baseTip, mergeBase, head
state        open | closed | merged, draft, mergeable: yes | no | computing
checks       every run and status on head: name, appId, appSlug, conclusion, completedAt
required     known | unknown, and the contexts with the app each is bound to
threads      total, unresolved, each unresolved root id; pagesRead, complete
reviews      id, url, state, commit, authorId, authorType, submittedAt, editedAt, bodyDigest
comments     id, authorId, authorType, createdAt, editedAt, bodyDigest
completion   complete | incomplete(failures[]) | moved
observedAt, retryAfter, digest
```

Rules:

1. The collector reads the target, reads every page, then reads the target again. A different base tip or head makes the observation `moved`. Nothing from it is used.
2. A page limit with more pages, a repeated cursor, a malformed list, an off-host link, a GraphQL answer with `errors` and data, or a 5xx makes it `incomplete`. Each failure names the list.
3. Empty is a claim. `threads.total = 0` is valid only with `complete`. A 404 on statuses is "no statuses" only when the commit itself was read.
4. `required` comes from GitHub: the `isRequired` flag on each context of the head's status rollup, and the branch rules for a required context that never reported. When neither can be read it is `unknown`. This is GitHub's "required", not the profile's review block. The Reviews "Required" column keeps the profile's meaning.
5. An author is matched by `authorId`, GitHub's numeric account id. A login, a display name and a green check from an app with the same name do not match.
6. Bodies stay local. The observation carries their sha256. The verdict parser in §3.2 reads the text inside Sindri and stores the parser's result, not the text.

The digest is the sha256 of the canonical JSON without `observedAt` and `retryAfter`.

### 3.2 The readiness decision

The key, in this order: `host`, `repositoryId`, `number`, `baseRef`, `baseTip`, `mergeBase`, `head`, `diffDigest`, `scopeDigest`, `policyRevision`.

- `diffDigest` is `git patch-id --stable` of `mergeBase..head` over every file. Sindri computes it in the profile's checkout of the repository, from fetched objects. The review skill's `diff_id` leaves lockfiles out (§2.2 S3), so it is a second field, `reviewableDiffId`.
- `scopeDigest` is the effective digest of the frozen brief (§3.4), or `none` for a PR with no brief.
- `policyRevision` is the sha256 of the effective policy. The policy is the toolkit default overlaid by the `readiness` block of `.agentic-workflow/repo.json`. Sindri reads that block at `baseTip`. A PR can't loosen its own gate.

The decision:

```json
{
  "apiVersion": 1,
  "key": { "host": "github.com", "repositoryId": 911, "number": 5240, "baseRef": "main",
           "baseTip": "46b9eed", "mergeBase": "0e499b0", "head": "b7c8d9e",
           "diffDigest": "3f1c", "scopeDigest": "none", "policyRevision": "9ad2" },
  "generation": 7,
  "verdict": "hold",
  "reasons": [
    { "code": "bot.stale", "kind": "failed", "source": "review 2291 on a1b2c3d",
      "owner": "bot", "next": "Wait for Bugbot on b7c8d9e" },
    { "code": "proof.stale", "kind": "failed", "source": "proof packet p-12, item REQ-2",
      "owner": "agent", "next": "Re-run the evidence for REQ-2 on b7c8d9e" },
    { "code": "review.stale", "kind": "failed", "source": "receipt r-31, diff 2aa0",
      "owner": "agent", "next": "Run /review on b7c8d9e in a fresh session" }
  ],
  "passed": ["checks.required", "threads", "conflict"],
  "inputs": { "observation": "sha256:...", "receipt": "sha256:...", "proof": "sha256:..." },
  "decidedAt": "2026-12-16T22:02:11Z"
}
```

`verdict` is `ready` or `hold`. There is no third value. Reasons sort by `code`, then `source`. `kind` is `failed` (the fact was read and is bad) or `unknown` (the fact could not be read). Shortened shas above are for the page. The record holds full ones.

The reason codes:

| Code | Means | Owner | Clears by |
|---|---|---|---|
| `observation.incomplete` | a page failed or was cut | sindri | an automatic retry after `retryAfter` |
| `observation.moved` | a push or base move during the read | sindri | the queued reread |
| `checks.red`, `checks.pending` | a check on head failed or runs | agent, ci | a fix, or time |
| `checks.required.missing` | a required context has no run on head | ci | the run |
| `checks.required.unknown` | the required set could not be read | owner | open decision 4 |
| `conflict`, `mergeable.unknown` | GitHub says no, or still computes | agent, sindri | a merge of base, or a reread |
| `threads.open` | unresolved threads, with their ids | agent | `/addressReview` |
| `bot.missing`, `bot.stale`, `bot.adverse`, `bot.unverified` | no clean Bugbot review on head, one on an older commit, a later finding, or the wrong account | bot, agent | a clean review on head |
| `review.missing`, `review.stale`, `review.self`, `review.open` | no receipt, one for another diff, one by an author session, or blocking findings still open | agent | `/review` in a fresh session |
| `proof.missing`, `proof.stale`, `proof.inaccessible`, `proof.unsupported` | per requirement, from the proof bundle | agent | the proof skill |
| `scope.missing`, `scope.changed` | no frozen brief where the policy needs one, or the source changed with no amendment | owner | an amendment or a confirmation |
| `card.paused` | the card is hands-off or paused | owner | the owner |
| `policy.unknown` | a policy or record version this build can't read | owner | an upgrade |

Three rules close the same-commit holes. A dismissed review, a deleted artifact and a changed policy each change an input digest. The service compares `inputs` and the key on every request. A cached `ready` with a different input digest is not returned.

The Bugbot verdict (`BugbotVerdict`) is `clean` only for a review that is not dismissed, whose `authorId` is the configured id, whose `commit` is `head`, and whose body matches one of the allowlisted clean formats in full. An edited body with no stored earlier digest, a clean phrase inside a quote, silence, a green check and a resolved thread are never `clean`. A later adverse review or comment from the same account on `head` wins.

The command, read-only:

```text
sindri reviews readiness <owner/name#N | link> [--recheck] [--json]
GET  /sindri/reviews/{owner}/{repo}/{number}/readiness
POST /sindri/reviews/{owner}/{repo}/{number}/readiness/recheck
MCP  review_readiness
exit 0 ready · 1 hold · 2 error or not running
```

A skill treats exit 2, an `apiVersion` it doesn't know and unparseable output as a hold. No skill keeps its own cached pass.

### 3.3 The review receipt

The receipt says: this reviewer session, in this worktree, reviewed this diff with these lenses, and left these findings open.

It is a frozen `review` packet. `/review` writes `review.json` from the state file it already keeps, then runs `aw-packets freeze --kind review`. The frozen hash is the receipt's digest. The fields `review.json` gains:

```text
target         repo, number, baseTip, mergeBase, head, diffDigest, reviewableDiffId
reviewer       provider, sessionId, worktree, startedAt, finishedAt
authors        the session ids recorded for this branch
lenses         each lens run, and each skipped with its reason
duplicates     ok(n findings) | notIndexed | toolError | timedOut | notRun, with the index commit
findings       id, severity, disposition, failingCase, fixCommit, rerun, threadId, remoteState
```

Rules:

1. `reviewer.sessionId` in `authors` holds with `review.self`. So does a reviewer worktree that is the authoring worktree.
2. The receipt is valid for one `diffDigest`. A fix, a rebase that changes the diff, or a lockfile change makes it `review.stale`. A base move that leaves the whole diff identical keeps it (open decision 3).
3. A blocking finding with no `fixCommit` and `rerun`, or whose remote thread is unresolved, holds with `review.open`. A local fix does not close a remote thread.
4. A finding that comes back after two fixes is reported to the owner. It is not fixed a third time.

How Sindri knows the author sessions: each authoring skill (`shipRelease`, `specToProvenPR`, the `addressReview` implementers) appends its session id to `$AW_DIR/reviews/<n>-authors.jsonl`. This stops an honest mistake, the same session reviewing its own fix. It does not stop an agent that lies about its id, and it is not meant to.

### 3.4 The frozen brief and the proof bundle

**The brief.** A scoping packet already holds `brief.md`, `sources.json` and `acceptance.json`. Ph7 types `sources.json`:

```text
source       kind (linear-project | linear-document | linear-milestone | file), id, revision, digest, readAt
original     the digest of the packet as first frozen
amendments   ordered: id, reason, approvedBy (a human actor), at, parent digest, the item ids it adds, supersedes or drops
effective    the digest after the last amendment
```

The original packet is never rewritten. An amendment is a new frozen packet that names its parent. A later issue description that differs from the frozen brief changes nothing by itself. It raises `scope.changed` until the owner amends or confirms. The requirement id is the acceptance item id that exists today.

**The proof bundle.** A frozen `proof` packet. Its `acceptance.json` already ties each passing item to evidence with a path, a sha256 and a commit. Ph8 adds, per evidence entry: the entry point exercised (route or command), the fixture and the seeded role, the expected and the observed result on base and on head, the persisted result where one applies, and whether the reviewer's identity could open the artifact.

`ProjectProofReader` joins the brief and the bundle and returns one state per active requirement:

| State | Means |
|---|---|
| `verified` | evidence for this diff, hashes match, the reviewer can open it |
| `elsewhere` | assigned to a named sibling PR. It does not close the project |
| `deferred` | an amendment dropped or postponed it, approved by a human |
| `stale` | evidence exists for another diff |
| `missing` | none of the above |

A PR is not held for a requirement another PR owns. The project is: Ph15 closes it only when every requirement is `verified` or `deferred` across the sibling PRs.

### 3.5 One writer and the generation fence

One coordinator runs inside `sindri serve` on the pilot Mac. Everything that wants a decision sends it a key: the Reviews page, a board card, the recheck verb, the poll.

1. The coordinator appends `review.readiness.requested` with generation `g`, one more than the newest for this repository id and PR. The append is conditional on the newest still being `g - 1`.
2. It collects the observation and reads the receipt and the bundle.
3. It appends `review.readiness.decided` with `g`. The append is conditional on three things: `g` is still the newest, the key recomputed now equals the key at step 1, and the card's version and hands-off flag are unchanged.
4. A refused append means the result is thrown away. One reread is queued, never more than one.

Two deliveries of the same event and a manual recheck inside one collection produce one generation and one decision. A worker that restarts reads the ledger: a `requested` with no `decided` is run again under a new generation.

Triggers. Sindri has no webhook, so a push is seen by polling. The poll uses `IForge.GetPullDigest`, whose `Version` changes when anything on the PR changes. It runs every 60 s for a PR with an open decision, backs off to 15 min for an unchanged one, and runs once on wake. Comments can change with no push, so `Version` matters more than the head sha.

Before any write a later phase authorizes, the caller asks for a recheck and compares the returned key with the one it holds. A decision is never a permit by itself.

What this does not stop: a person who presses "Ready for review" on github.com. Local checks can't. The next poll records a decision that says so.

## 4. Safety limits

These hold in every phase:

1. No automatic merge, deployment, rule installation or provider rotation.
2. Observation first. Through Ph4a the decision is shown and logged, and no skill changes what it does because of it.
3. Unknown means hold.
4. Sindri itself never calls `gh pr ready`. A skill may, in Ph4b, only when a person passed `--ready` and a recheck returned `ready` for the same key.
5. Private things stay local: transcripts, source comments, credentials, personal identifiers, evaluation cases. Only reviewed synthetic fixtures and totals leave the box.
6. A learning proposal can't change the live policy. The owner promotes it through a normal PR, which passes this same gate.
7. Participation is per repository: `readiness.mode` in `repo.json` is `off` (default), `observe` or `enforce`. Turning it `off` is the rollback for every skill phase.

## 5. Who owns what: Needs You and the card

Four open issues touch the same surfaces. The split:

| Thing | Owner | What this spec's PRs do |
|---|---|---|
| The one Needs You queue, its grouping, filters and empty-versus-unavailable states | issue 5250 | Emit one row source. The row's decision identity is the hash of the decision key plus its sorted reason codes. Build no queue, no filter, no grouping |
| Answering inline with a recommendation and evidence | issue 5251 | Supply the fields it shows: observed, decision, recommended option, tradeoff, proof links. Build no answer control |
| Resuming the waiting run exactly once after an answer | issue 5252 | After an answer, ask the coordinator for a recheck. The generation in §3.5 fences decision writes per PR. Issue 5252's fence is per run, node, attempt and card version. They are two different fences and neither replaces the other |
| One card through intake, build, review and verification | issue 5247 | Read the card id and version. Never create, merge or re-key a card. "Find the existing draft" in Ph13 is `IForge.FindPull` by head branch and marker, not card logic |
| Batched low-risk answers | issue 5254 | A readiness hold is never in a batch |
| The daily digest and quiet rules | issue 5255 | Emit one event per changed decision. Issue 5255 decides whether it is shown |

Order: Ph14 needs the row source to exist, so it can merge before issue 5250. Its row then shows in the Needs-you list that main has now (`NeedsYouKind.Question`). When issue 5250 lands, the row joins the grouped queue with no change here.

## 6. The surfaces

Three places show the same decision. None of them computes it. Each reads the views row.

### 6.1 Reviews list

One new cell per row, after "Required". Five states:

```text
Yours
 #5231  Strict thread paging         CI passing · Required none open · Ready for review · b7c8d9e · 2 min ago
 #5240  Drafts by default            CI passing · Required none open · Held: 3 reasons · b7c8d9e
 #5244  Freeze the brief             CI passing · Required 1 open    · Checked at 91aa0c2. Head is now 4e5f6a7
 #5249  Duplicate scan on every diff CI running · Required not read  · Not checked yet
 #5251  Proof per requirement        CI passing · Required none open · Couldn't check: GitHub didn't answer (23:45)
```

| State | When | Words | Action on the row |
|---|---|---|---|
| Empty | no decision for this PR | "Not checked yet" | Recheck |
| Ready | newest decision is `ready` and its key matches the row's head and base tip | "Ready for review · `<sha>` · `<age>`" | none |
| Hold | newest decision is `hold` with a `failed` reason | "Held: N reasons" (one reason: its text) | open the PR page |
| Stale | the newest decision's key no longer matches | "Checked at `<old>`. Head is now `<new>`" | Recheck. Never shown as ready |
| Unknown | every reason is `unknown` | "Couldn't check: `<why>` (`<time>`)" | Recheck |

A repository with `readiness.mode: off` shows no cell. The stale state is the rule from the issue: a cached count is never upgraded to a pass.

### 6.2 PR page: the Readiness panel

```text
Readiness                                                        [ Recheck ]
Held at b7c8d9e against main 46b9eed · checked 14:02 · policy 9ad2

 1  Review receipt is for an older diff                 agent   Run /review on b7c8d9e in a fresh session
 2  Bugbot's last clean review is on a1b2c3d            bot     Waiting for Bugbot on b7c8d9e
 3  Proof for REQ-2 ran on a1b2c3d                      agent   Re-run the evidence for REQ-2

Passing: 6 of 6 required checks · 0 open threads of 14 (all pages read) · no conflict
```

- The header names the head, the base tip, the time and the policy, so a person can tell which revision it is about.
- Each reason is one line: what is wrong, who acts, the next action. The source (review id, packet id, check name) is a link.
- "Passing" lists what was read and good, with its counts. "0 open threads of 14 (all pages read)" is the difference between verified empty and unknown.
- Recheck answers within 2 s with "Checking..." and keeps the old reasons greyed until the new decision lands. A recheck that raced a push says "A push arrived during the check. Checking again."
- Ready state: "Ready for review at b7c8d9e" and the Passing line. No button marks the PR ready. The panel says "Mark it ready on GitHub, or run prChampion with --ready."
- Empty state: "Not checked yet. Recheck reads GitHub and your local review and proof records."
- Observe mode adds one line: "Observing only. Skills don't act on this yet."

### 6.3 Needs-you

A row appears only when a person can resolve the hold: owner is `owner` in the reason table (`checks.required.unknown`, `scope.missing`, `scope.changed`, `card.paused`, `policy.unknown`), or a finding came back after two fixes. Waiting on CI, on Bugbot or on an agent is never a row. It stays on the PR page.

```text
Needs you
 The brief for "Loan reminders" changed after it was frozen          toolshed/loan-desk#14 · 12 min
   The Linear project description differs from the frozen brief (2 items).
   [ Amend the brief ]  [ Keep the original ]            Evidence: the two changed items
```

One row per decision identity. The same hold reached from the card, the Reviews page and a workflow is one row. An answer never waives missing proof: it schedules a recheck. An answer from a session, or a timeout default, is recorded and changes nothing. Empty state and the stale-source state belong to issue 5250.

### 6.4 Board card

One chip on a card bound to a PR, beside the review and CI chips the card already shows (`BoardPrStatus`):

```text
┌────────────────────────────────────┐
│ ENG-412  Loan reminders            │
│ loan-desk#14 · draft               │
│ CI passing · Review waiting        │
│ Held: 3 reasons                    │
└────────────────────────────────────┘
```

| State | Chip |
|---|---|
| Empty | none |
| Ready | "Ready for review" |
| Hold | "Held: N reasons" |
| Stale | "Checking..." while a recheck runs, else "Out of date" |
| Hands-off | "Paused by you", and no recheck is scheduled |

A click opens the PR page's panel. The card stores no readiness: it reads the views row by its PR, so eligibility never lives in the stored card. The project card in Ph15 adds one line: "2 of 3 requirements verified · 1 missing (REQ-3)".

### 6.5 Speed

Budgets from the issue, measured at p95 in the app: 200 ms to show a cached decision, 100 ms for the local evaluation without the GitHub read, 2 s to acknowledge a recheck. GitHub's latency is reported apart from these.

## 7. Phases

The issue's 17 PRs become 19. Two are split, none is dropped, and every initiative keeps its PRs.

- **Ph1 splits into Ph1a and Ph1b.** Ph1a fixes three silent truncations in reads that exist. It changes no port and is safe to merge alone. Ph1b adds a method to `IForge`, which touches every adapter, fake and public API file. Mixing them hides a real bug fix behind a port change.
- **Ph4 splits into Ph4a and Ph4b.** The issue's text says "observe first, enable writes only after PR 8 and the pilot", but its graph lets PR 4 start after PRs 2 and 3. Ph4a is the observing half. Ph4b is the enforcing half, behind the pilot and an owner decision.
- **Ph5 and Ph6 shrink.** PR 5179 landed their rules as review lenses. What is left is making the results machine-read and making unknown visible.
- **Ph16 moves earlier.** Reading a deploy receipt needs nothing from the board. Only Ph17 needs Ph15.

Every phase lists its acceptance tests by the names the issue gave, so a `Covers:` line can claim them.

### Ph1a Forge: complete reads

Makes existing reads fail loudly when they are cut. No port change.

- Changes: `GitHubApi.All` returns a typed failure at the page cap and on an off-host link. `GitHubForge.CheckRuns` and `CommitStatuses` return `More` as a failure. `ThreadFlags` pages `reviewThreads` by `endCursor` and checks `totalCount`.
- Tests: ThreadBeyondFirstPage, ValidEmptyAndIncomplete, ForeignContinuation, BoundedReplay.
- Needs: recorded Forge fixtures (scripted HTTP pages). Nothing else.
- Rollback: revert. Display reads then cut lists as they do today.
- Risk: a PR with more than 2,000 comments now shows an error line on Reviews where it showed a short list. That is the intent.

### Ph1b Forge: the observation

- Changes: `IForge.Observe(ForgeRef)` returning `PullObservation` (§3.1). The GitHub adapter, the file adapter (`WorldForge`, with seeded target moves and no default passing observation), the fakes, the public API files and `ForgeReadContract`. `ForgePullRequests` maps it to a Sindri type.
- Tests: MovingTarget, RequiredContextIdentity, TrustedReviewIdentity.
- Needs: Ph1a.
- Rollback: turn the reader off. The policy then gets `observation.incomplete`. It never falls back to the display cache.

### Ph2 Sindri: the decision

- Changes: `Core/Reviews/ReviewReadiness.cs`, `BugbotVerdict.cs`, `Features/GetReviewReadiness/`, the verb, the two routes, the MCP tool, the two ledger events, a views table, API goldens. `ReviewSummaryReader` is not changed: its `Newest` fallback stays for display and is never an input.
- Tests: ExplicitBotClean, BotCounterexamples, SameHeadChangedInputs. Add: a `repo.json` read at `baseTip`, not `head`.
- Needs: Ph1b. Receipt and bundle are read when present. Until Ph3 and Ph8 merge they are `review.missing` and `proof.missing`.
- Rollback: turn the verb off. Drafts stay held.

### Ph3 Skills: the review receipt

- Changes: `prepare-diff.sh` prints `base_tip` and the whole-diff digest. `/review` writes and freezes the receipt (§3.3). `addressReview` (Step 9 and Step 10) links finding, failing case, fix commit, rerun, reply and the remote thread's state. The authoring skills append to the authors file.
- Tests: IndependentFinalDiff. A reviewer who authored an earlier fix is rejected. A changed merge base that changes the diff reopens.
- Needs: the receipt contract in §3.3, which this spec fixes. It can be built beside Ph2 and merges after it.
- Rollback: stop writing receipts. Open passes go to `review.missing`.

### Ph4a Skills: observe through one gate

- Changes: `shipRelease` opens every PR of a participating repository as a draft. `prChampion` Step 2 no longer runs `gh pr ready` before Step 3. Step 3 calls `sindri reviews readiness` and prints its reasons beside the four old gates. The old gates still decide. Each disagreement is appended to `$AW_DIR/pr-champion/<n>-shadow.jsonl`. The skill's own `reviewThreads(first:100)` query and the `|| echo '[]'` on required checks go away.
- Tests: DraftWithoutProof, ProviderParity (the same fixtures through the four provider wrappers give the same sorted reasons and no write).
- Needs: Ph2, Ph3.
- Rollback: `readiness.mode: off`.

### Ph4b Skills: enforce

- Changes: the shared decision replaces the four gates. `--ready` is the person's authorization. The skill rechecks, compares the key, runs `gh pr ready`, reads the PR back and reports a race. An existing public PR is never moved back to draft without the owner.
- Tests: ReadyRace.
- Needs: Ph8, the pilot's exit (§9) and open decisions 1 and 2.
- Rollback: `readiness.mode: observe`. Drafts and decision history stay.

### Ph5 Skills: find the existing owner

What PR 5179 left open:

- Changes: `dup-index.sh` runs for every diff with a logic change, and its four failure states stay distinct in the receipt's `duplicates` field. `/review` runs the repository's import-boundary command when `repo.json` names one, and records each owner and caller it found. `review-proof-gates.md` stays the owner of the rules. `review-prevention.md` from PR 5209 keeps only the per-change table and links to it.
- Tests: OwnerAndCallerCoverage, DuplicateScanUnavailable, the import cycle case.
- Needs: a repository index (`sindri index duplicates`). With none, the receipt says `notIndexed`, and the policy decides whether that holds.
- Rollback: drop the policy rule. The report stays.

### Ph6 Skills: run the application's regression checks

- Changes: `repo.json` names the regression commands by impact, and their budgets. `evidence-select.sh` locates candidates only. A candidate is accepted only when its record's head and whole-diff digest match. `verify-web` checks service health, the seeded actor and flags before it runs.
- Tests: PersistedSave, PartialWriteAndFlag, the direct-helper rejection, old client against new server.
- Needs: Ph5. The application owns the fixtures in the issue's "Which repo owns the check" table. The toolkit refuses a missing one. It does not write them.
- Rollback: turn the selector off and run the full configured suite.

### Ph7 Packets: freeze the brief

- Changes: a typed `sources.json` (§3.4) under a new schema version, the amendment chain, a line-packet reference to the effective digest. Old frozen fixtures keep their hashes. `specToProvenPR` maps each accepted outcome to an acceptance item id, an owner and a planned proof.
- Tests: OriginalScopeSurvivesAmendment. An edit to the frozen brief is rejected even when the new issue text matches it.
- Needs: open decision 6 (how the Linear original is read).
- Rollback: pin the old schema version. Every original digest stays.

### Ph8 Packets and Sindri: proof per requirement

- Changes: the evidence fields of §3.4, shared validate-and-freeze checks, `ProjectProofReader`, `CheckProvenanceService` stops a database fixture of unknown provenance, `ui-evidence` checks viewer access.
- Tests: MissingSiblingCoverage, EvidencePreconditions, FreezeMatchesValidation, the empty-fixture screenshot rejection.
- Needs: Ph2, Ph6, Ph7.
- Rollback: the old schema stays readable. Proof of an unsupported version holds.

### Ph9 Sindri: group confirmed corrections

- Changes: `addressReview` writes one private outcome per finding after it verified the final head: confirmed fix, accepted tradeoff, false positive or failed reply. `EvolutionService.Save` takes those outcomes and decision disagreements as a second input, one bounded page at a time, and moves its cursor only after the save commits. Two independent confirmed occurrences nominate a candidate. A retry or a duplicate comment adds no support.
- Tests: SteeringMinerRunTests (a truncated batch, an injected command, a missing provider), ConfirmedCorrectionOnly, ReplayAfterSave.
- Needs: Ph4a.
- Rollback: stop the intake. Rejection history stays.

### Ph10 Evals: compare all four providers

- Changes: provider adapters in `scripts/skill-evals.sh` beside the Claude path, each with stub tools, a temp home and denied external writes. A frozen evaluation plan before any draft. A paired matrix: baseline and candidate, the same held-out cases, three repeats per provider.
- Tests: LineageIsolation, PairedProviderMatrix (all 240 cells for ten cases, or the run is refused before launch).
- Needs: Ph9 and open decision 7.
- Rollback: pin the prior rule. Keep the failed fixture.

### Ph11 Sindri: propose tested simplifications

- Changes: the template `review-learning-v1`, started by hand, with an optional weekly schedule. `SkillProposer` prefers a deterministic check in one shared helper, and needs a synthetic failing example, a legitimate counterexample, an owner and a retirement condition. A draft that fails the leak gate is held.
- Tests: SkillProposerRunTests (a private draft can't publish, install, edit a live workflow or send raw evidence to a provider).
- Needs: Ph10.
- Rollback: pause the graph. Cancel open drafts.

### Ph12 Sindri: retire unused rules

- Changes: the template `toolkit-maintenance-v1`. A manifest beside the proposal tracks canary, adoption and retirement. `ProposalState` is not changed. One deletion per proposal, one opted-in repository first.
- Tests: CanaryRetirement. A deletion is held when an optional pack or a dynamic caller could still use the target.
- Needs: Ph11.
- Rollback: restore the pinned revision and rerun its fixture.

### Ph13 Board: connect intake and delivery

- Changes: PR 5209's three templates carry the effective brief digest where they carry `trigger.payload.revision` today. A changed digest pauses the run. Draft creation depends on open decision 5.
- Tests: resume after draft creation, where a repeated card event finds the existing draft. A new scope hash pauses the run.
- Needs: Ph7, Ph8, PR 5209 merged.
- Rollback: pause new card starts. Linked drafts stay.

### Ph14 Board: recheck on the board

- Changes: the coordinator and the generation fence (§3.5), the poll, an opt-in recheck template, the Reviews cell, the PR page panel, the Needs-you row source and the card chip (§6). No GitHub write.
- Tests: DuplicateDeliveryOneWriter, PushBetweenPages, PauseWhileViewsLag, RestartAfterAppend, NoImplicitApproval, MissingProofStaysVisible, HandoffHasNoExternalWrites.
- Needs: Ph4a, Ph8, Ph13. UI PRs carry before-and-after shots.
- Rollback: pause the template. Invalidate open generations. Keep the receipts.

### Ph15 Board: audit sibling PRs together

- Changes: the template `project-audit-v1`. After each sibling merge it joins the approved requirements, the merge shas, the owners and the proof by project revision. The project card shows verified, deferred, stale and missing apart.
- Tests: three requirements over two green PRs. Hold when one is missing or two callers enforce conflicting rules. Reopen on a revert.
- Needs: Ph14.
- Rollback: pause the audits. Per-PR proof stays.

### Ph16 Skills: identify the deployed revision

- Changes: `landAndDeploy` reads deploy receipts from the sources the repository already has and maps a squash commit to a build digest, an environment and a flag cohort. Review-ready, merged, deployed and verified are four separate facts. No deploy credential enters a workflow.
- Tests: reject staging, an earlier production artifact, a partial rollout outside the cohort and a reverted release. Accept a verified squash mapping.
- Needs: nothing from the board. It can start with Ph4a.
- Rollback: turn the reader off. Outcomes read `unknown`.

### Ph17 Sindri: verify the production outcome

- Changes: the template `production-verification-v1`. It reuses `canary` with allowlisted read-only probes. Per requirement it pins the metric, threshold, minimum sample, window and owner before release. A breach opens one owner question with the evidence and a rollback link.
- Tests: a healthy deploy with a failing business invariant, an empty sample, a delayed event, a rollback. Only enough passing observations close the card.
- Needs: Ph15, Ph16.
- Rollback: pause the probes. Show the last verified observation.

### Ph18 Performance sweep

Measure the three budgets of §6.5 in the running app with the fixture of Ph14. Exit: p95 inside each budget, or a filed issue per miss.

### Ph19 Bug sweep

Exercise push races, partial reads, lost responses, paused cards, rollback, replay and rejected learning proposals. Exit: each finding has a fix or a written disposition.

## 8. Parallel plan

Five tracks. A track's phases are serial. Tracks run side by side.

| Track | Code | Phases in order |
|---|---|---|
| A | `src/Forge`, `src/Sindri` | Ph1a, Ph1b, Ph2, Ph14, Ph15 |
| B | `skills/` | Ph5, Ph6, Ph3, Ph4a, Ph4b |
| C | `src/Packets` | Ph7, Ph8, Ph13 |
| D | learning | Ph9, Ph10, Ph11, Ph12 |
| E | production and sweeps | Ph16, Ph17, Ph18, Ph19 |

```mermaid
flowchart LR
  P1a[Ph1a] --> P1b[Ph1b] --> P2[Ph2]
  P5[Ph5] --> P6[Ph6]
  P7[Ph7]
  P2 --> P3[Ph3]
  P2 --> P4a[Ph4a]
  P3 --> P4a
  P2 --> P8[Ph8]
  P6 --> P8
  P7 --> P8
  P7 --> P13[Ph13]
  P8 --> P13
  P4a --> P9[Ph9] --> P10[Ph10] --> P11[Ph11] --> P12[Ph12]
  P4a --> P14[Ph14]
  P8 --> P14
  P13 --> P14 --> P15[Ph15]
  P8 --> P4b[Ph4b]
  P16[Ph16] --> P17[Ph17]
  P15 --> P17
  P12 --> P18[Ph18]
  P17 --> P18 --> P19[Ph19]
```

What builds at the same time:

| Wave | Building together | Waits for |
|---|---|---|
| 1 | Ph1a, Ph5, Ph7, Ph16 | nothing |
| 2 | Ph1b, Ph6, Ph3 (against §3.3, after Ph5 in `skills/review/SKILL.md`) | Ph1a, Ph5 |
| 3 | Ph2 | Ph1b |
| 4 | Ph4a, Ph8 | Ph2, Ph3, Ph6, Ph7 |
| 5 | Ph9, Ph13, the pilot | Ph4a, Ph8, PR 5209 |
| 6 | Ph10, Ph14 | Ph9, Ph13 |
| 7 | Ph11, Ph15, Ph4b | Ph10, Ph14, the pilot's exit |
| 8 | Ph12, Ph17 | Ph11, Ph15, Ph16 |
| 9 | Ph18, then Ph19 | everything |

Wave 1 has four builders with no shared file. The widest wave after it is two or three. Ph2 is the one narrow point: three tracks wait for it, so it gets the first free builder and the first review slot. Ph3 is built in wave 2 against the contract in §3.3, so only its merge waits for Ph2.

Files two phases both touch, and the order: `skills/prChampion/SKILL.md` (Ph4a then Ph4b), `skills/addressReview/SKILL.md` (Ph3 then Ph9), `GraphTemplates.cs` (PR 5209, then Ph11, Ph12, Ph14, Ph15, Ph17, each one line), `skills/review/SKILL.md` (Ph5 then Ph3).

## 9. Pilot and exit

1. Before Ph4a merges: replay the historical failure shapes with synthetic fixtures. Test what the installed Bugbot does on a draft PR. If it never leaves a clean review bound to a commit, the pilot stays in observation (open decision 2).
2. Shadow 20 eligible PRs in a row on one Mac, in `observe` mode. Read every line of the shadow file. Each disagreement gets a verdict: the old gates were wrong, the decision was wrong, or the fixture was. One unsafe `ready` stops the pilot.
3. Twenty PRs show the thing runs. They don't show it is safe. Enforcement needs its own owner decision (open decision 1).
4. Weekly, against the week before the pilot: confirmed human corrections, repeats, missing proof, new regressions, uncovered requirements, duplicate logic, false holds, tokens, elapsed time, rules added and retired. Missing data is counted apart. Proposed targets: zero unsafe passes, under 10% false holds, 25% fewer repeats. No baseline exists yet.
5. If the pilot fails: pause the coordinator, set every repository to `off`, keep the evidence.

## 10. Proof

| Row | Check | Verifies |
|---|---|---|
| TP-1 | 150 threads over two pages with one open at position 130: the observation lists its root id | REQ-2, Ph1a |
| TP-2 | A 502, a GraphQL partial answer, a repeated cursor and a page cap each give `incomplete`. A real empty page gives `complete` with zero | REQ-2, Ph1a |
| TP-3 | The base tip moves between the two target reads: `moved`, zero mutations | REQ-2, Ph1b |
| TP-4 | A check from another app with the required context's name does not satisfy it | REQ-5, Ph1b |
| TP-5 | The same fixture through four provider wrappers: identical sorted reasons, zero writes | REQ-1, Ph4a |
| TP-6 | A clean Bugbot review on A and a push of B: `bot.stale`. A lookalike login: `bot.unverified` | REQ-5, Ph2 |
| TP-7 | A dismissed review, a deleted artifact and a changed policy on one head each drop a cached `ready` | REQ-3, Ph2 |
| TP-8 | A receipt whose reviewer session is in the authors file: `review.self` | REQ-4, Ph3 |
| TP-9 | A lockfile-only push: the whole-diff digest changes and the receipt is `review.stale` | REQ-3, REQ-4, Ph3 |
| TP-10 | Every hold in every fixture has a code, a source, an owner and a next action | REQ-6, Ph2 |
| TP-11 | Three requirements: one proven, one on a sibling, one omitted. The project is incomplete | REQ-7, Ph8 |
| TP-12 | Two event deliveries and a manual recheck: one generation, one decision | REQ-8, Ph14 |
| TP-13 | A session answer and a timeout default leave the hold in place | REQ-8, REQ-12, Ph14 |
| TP-14 | A ready decision emits zero GitHub mutations | REQ-12, Ph14 |
| TP-15 | Two independent confirmed fixes nominate one candidate. Repeats and false positives don't | REQ-9, Ph9 |
| TP-16 | A private draft can't publish, install or edit a live workflow | REQ-9, REQ-12, Ph11 |
| TP-17 | A repeated card event after draft creation finds the same draft | REQ-10, Ph13 |
| TP-18 | A healthy deploy with a failing business invariant keeps the card open | REQ-11, Ph17 |

## 11. Not verified

These could not be checked from the tree. Each is a risk to the phase named.

- What Bugbot writes when a commit is clean, and whether it reviews a draft at all (Ph2, Ph4b).
- Which GitHub read lists a required context that has not reported yet, and whether the pilot's token may call it (Ph1b).
- Whether Linear returns a revision for a project description, a document and a milestone (Ph7).
- Whether Codex, Cursor and Antigravity can each run an eval case headless with stub tools, and what 240 runs cost (Ph10).
- Which variable or hook gives a skill its session id on each of the four providers (Ph3).
- Where the scoping kind's meaning checks live now (Ph7). The comment names `ScopePacketChecks`. No such class is under `src/Sindri`.
- What calls the poll today. No file under `Aw.Sindri.Features` calls `Digest`. The context source sync was not read (Ph14).
- PR 5209 is open. Its template names and the `board_card` block can still change (Ph13, Ph14).

## 12. Open decisions for the owner

Each has a default. Work proceeds on the default unless the owner picks another.

1. **Who may move a PR out of draft once enforcement is on?** Default: only a person, by passing `--ready` to prChampion or pressing the button on GitHub. Sindri never does it by itself. The other option lets a board workflow do it for a card the owner marked "auto".
2. **What if Bugbot ignores drafts?** Then "stay a draft until Bugbot is clean" can never finish. Default: stay in observation and report it. The other option: a skill posts the comment that asks Bugbot to run on the draft. That is a GitHub write and needs the owner's yes.
3. **Does a moved `main` alone make a review and its proof stale?** Default: no. They stay valid while the PR's whole diff is byte-identical and there is no conflict. The decision is recomputed either way, which is cheap. The strict option redoes review and proof on every base move, and on this repository `main` moves many times an hour.
4. **When GitHub's required checks can't be read, what counts as required?** Default: the contexts named in `repo.json`, read from the base branch. With none named, hold with `checks.required.unknown` and a Needs-you row. The other option treats every check on the head as required.
5. **May a board workflow open the draft PR?** PR 5209's templates only work locally. Default: no new write path. The workflow ends with a local commit and tells the owner, who runs shipRelease. The other option adds a step that runs shipRelease under the push approval the boards design already has.
6. **Where does the original brief come from?** Default: Sindri reads the Linear project, its documents and milestones once, at freeze time, and stores their text digests. When the original can't be read, the owner confirms the text shown before the freeze. The other option is a manual export file.
7. **How much may the four-provider evaluation spend?** Ten cases are 240 runs, and today's cap is $60 a day for Claude alone. Default: measure the cost of one case on each provider first, then set a cap per evaluation. No matrix runs before that number exists.
8. **Who sets the production sample, window and rollback threshold per requirement?** Default: the requirement's owner writes them into the brief before release, and the freeze refuses a production requirement without them.
9. **Is `aw-meta merge-check` left alone?** Default: yes. It answers "may merge", after a person reviewed. A later change can make it read the same decision.
10. **19 PRs, not 17.** Default: take the split in §7 (Ph1 and Ph4 in two halves, Ph16 earlier). The other option keeps the issue's 17 and accepts one large Forge PR and a Ph4 that can't merge until the pilot ends.
