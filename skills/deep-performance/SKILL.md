---
name: deep-performance
description: "End-to-end performance engineering for 5x-100x gains: replay harness, ceiling prototype with parity, 4-lane research swarm, and parity-gated PR stack."
argument-hint: "[--mode full|replay|ceiling|swarm|fix] [--slug <name>] <workload, entry point or SLA target>"
allowed-tools: Bash, Agent, Read, Write, Edit, Glob, Grep, Skill, WebSearch, WebFetch, AskUserQuestion
---

# Deep Performance Engineering

Stack-agnostic performance workflow for step-function (5x to 100x+) throughput, tail-latency, or memory gains across any language, runtime, and datastore. Use it when local micro-tweaks cannot close the gap. Back every architectural swing with production-shaped replays, a native ceiling prototype, a 4-lane research swarm, and bit-exact parity checks.

<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).

Every run ends with the [Result block](#result-block), whatever the outcome: complete, parity failed, blocked, stopped, or a question back to the person. Run its gate now, before the first step, so you know `AW_RESULT` before anything else. Under `AW_RESULT=1` your final reply opens with the `aw-result` block; the result file never stands in for it.

## Engineering ethic

- **Fix the root cause first.** Do the hard, right thing. Reject workarounds, embrace the pain and fix the slow algorithm,
  query, layout or lock. Caching, timeouts, limits and caps are a crutch until the underlying code is fast.
- **Push to the limits of physics on hot paths.** Never accept the first working result or the first pass under budget.
  Compute hardware limits in memory or disk bandwidth, CPU cycles, cores, I/O round trips, allocations or frame time
  (`16.6 ms` at 60 Hz, `8.3 ms` at 120 Hz). Iterate hard until the code runs near that floor, and keep only measured,
  parity-verified gains.
- **Leave cold paths simple.** Apply this rigor to hot paths, data views and scale loops; keep cold bugfixes minimal.

## When to use

- An incident, load test, or growth forecast breaks a hot path. The workload needs a 5x to 100x+ gain in throughput, p95/p99 latency, memory, or cost.
- A write path, query engine, worker pipeline, stream fan-out, serializer, or compute kernel hits structural contention, write amplification, allocation cliffs, or O(N) rebuilds.
- You need hard numbers to choose between optimizing the current runtime and moving a boundary to Rust, Zig, C, or Blood.

Not this skill: small local refactors (`/simplify`), functional bug hunting without a scale bottleneck (`/rootCause`), or reviewing a design doc in prose without benchmarking (`/archReview`).

## Inputs and modes

- **Target** (required): the workload, service, entry point (`file:line`, endpoint, RPC, job, or command), and target SLA (throughput, tail latency, consumer count, memory cap). If the request names no target or SLA, **Ask the user** before benchmarking (under Sindri, emit `waiting` instead).
- **`--mode full|replay|ceiling|swarm|fix`** (default `full`):
  - `full`: run Steps 1 through 5 end to end and write `report.md`.
  - `replay`: run Step 1 only and write `baseline.json` plus a stage summary in `report.md`.
  - `ceiling`: run Step 2 against an existing corpus and write `ceiling.md` plus a stage summary in `report.md`.
  - `swarm`: run Step 3 (4-lane swarm) and write ranked bottlenecks to `swarm/` and `report.md`.
  - `fix`: run Steps 4 and 5 using existing baseline, ceiling, and swarm artifacts and write `report.md`.
- **`--slug <name>`**: output folder name under `$AW_DIR/deep-performance/<slug>/` (default: short kebab-case slug from the target).

## Under Sindri (`AW_RESULT_SKILL=deep-performance`)

Only when the Result block's gate printed `AW_RESULT_SKILL=deep-performance`:

- Write the final JSON result to `AW_RESULT_FILE` instead of `$AW_DIR/results/`. Include every key from the `aw-result` example below.
- Put any question for the person in `"waiting": "<one-line question>"`, print the `aw-result` block, and end the turn. Never call AskUserQuestion.
- Always write `$AW_DIR/deep-performance/<slug>/report.md` before finishing with `status: "complete"`, in every `--mode`.
- In `replay`, `ceiling`, and `swarm` modes, push nothing and set `"pr": "none"`.
- In `full` and `fix` modes, push to `$AW_SINDRI_BRANCH` and open a draft PR when the sandbox permits pushes. If pushes stay off, keep local commits and set `"pr": "none"`.

## Output layout

Write all non-code artifacts (reports, measurements, swarm briefs, parity logs) under `$AW_DIR/deep-performance/<slug>/` using absolute paths (never commit scratch reports into the target repo). Source `repo-slug.sh` in every shell block that reads `$AW_DIR`:

```bash
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
source "$SHARED_DIR/repo-slug.sh"
echo "$AW_DIR"
```

```
$AW_DIR/deep-performance/<slug>/
├── baseline.json      # Step 1: full baseline metrics vector, host metadata, replay command
├── ceiling.md         # Step 2: systems-language prototype, hardware floor, bit-exact parity proof, backportable wins
├── swarm/             # Step 3: per-lane findings (patterns.md, storage.md, forensics.md, invariants.md)
├── parity.md          # Step 5: zero-diff parity matrix, before/after comparison, PR stack plan
└── report.md          # End-to-end summary: bottleneck ranking, wins, numbers, deploy order
```

## Step 1: Build a faithful replay harness first

Do not tune from code reading alone or from synthetic 10-row unit fixtures. Build a repeatable, stack-appropriate harness that reproduces the production failure or target SLA against the real system shape.

1. **Match real shape, data, and storage:** Replay steady and bursty arrival curves, real payload sizes, data skew, and live fan-out. Match the real datastore layout (tables, indexes, triggers, partitions, caches, queues, replication, or filesystems). Use sanitized production snapshots or recorded traffic traces whenever available.
2. **Isolate load generators:** Run HTTP, gRPC, GraphQL, WebSocket, queue producer, or CLI load generators in separate OS processes (or separate hosts). In-process clients distort server CPU, GC pauses, peak RSS, thread-pool contention, and scheduler/event-loop lag.
3. **Measure the full vector:** Capture every signal in `$AW_DIR/deep-performance/<slug>/baseline.json`:
   - Throughput (`ops/s`, `writes/s`, `frames/s`, or `items/s`)
   - Latency distribution (`p50`, `p95`, `p99`, `max`)
   - Refusals, backpressure drops, timeouts, and error rate
   - Compute and memory: server CPU %, peak RSS, heap/allocation rate, GC pause time, thread-pool queue depth, or event-loop lag
   - Storage and I/O: datastore commit counts, round trips per operation, lock waits, IOPS, disk/WAL bytes, network bytes
4. **Prevent measurement bias:** Warm up JIT compilers, connection pools, and caches consistently. Alternate run order (`before -> after`, `after -> before`) on the same host and record CPU model, core count, memory, and load average. Never plot isolated microbenchmark rates on the same axis as end-to-end replay rates. Use `aw-run` for long benchmark outputs so full logs stay on disk.

## Step 2: Build a systems-language ceiling prototype

Port the hot kernel (algorithm, state machine, entity reactor, query engine, serializer, or write loop) to Rust, Zig, C, or Blood. Pick a compiled, memory-controlled toolchain installed on the host (`rustc`/`cargo`, `zig`, `cc`, `blood`). Run it against the exact same fixtures and datastore inputs as Step 1.

1. **Require bit-exact parity first:** Never trust a prototype timing number without a parity pass. Verify **0 diffs** against production across every output record, decision, refusal code, ordering, and checksum.
2. **Record the hardware floor in `$AW_DIR/deep-performance/<slug>/ceiling.md`:**
   - **True floor:** Knowing the hot kernel takes 1.8 ms on 1 core (not 98 ms) prevents quitting after a 2x tweak.
   - **Algorithmic wins to backport:** A tight native loop forces data-oriented design. Single-pass scans, flat layouts, bitsets, incremental indexes, coalesced writes, and encode-once frames often backport straight to production.
   - **Runtime boundary decision with numbers:** Keep one runtime when architectural changes hit the SLA with 3x to 5x headroom. If GC pauses, GIL limits, or single-thread loop ceilings still block the SLA, you already have a verified native boundary and benchmark.

## Step 3: Fan out a parallel 4-lane research and forensics swarm

Before designing or writing production code, read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/deep-performance/references/swarm-briefs.md`. Fill in the placeholders with the workload, SLA, datastore, and entry points from Steps 1–2. Then **Dispatch in parallel** four read-only subagents (tier: strong for forensics and invariants, default for patterns and storage):

1. **Lane 1 (Industry high-burst patterns):** Study exchanges, ticketing engines, inventory ledgers, stream processors, and realtime collaboration servers. Compare single-writer serialization with group commit, distributed locks, and optimistic concurrency. Cover admission control, backpressure, fan-out multiplexing, and slow-consumer resync.
2. **Lane 2 (Storage and commit physics):** Analyze contention and durability on the target datastore (SQL, NoSQL, embedded KV, log/queue, or filesystem). Cover lock ordering, WAL or fsync group commit, bulk batched writes, and per-item failure isolation. Audit write amplification from indexes, triggers, outbox rows, and framework tables vs domain idempotency.
3. **Lane 3 (Hot-path `file:line` forensics):** Trace the live path from entry point to completion with exact `file:line` citations. List every datastore or network I/O call (primary vs replica, serial vs parallel, duplicate reads). Note every lock, queue, decode boundary, O(N) rebuild, sort, or per-consumer allocation.
4. **Lane 4 (Invariant and rolling-deploy audit):** List every rule an aggressive optimization could break. Audit domain caps and ordering, idempotent retries and unknown commit outcomes, writer-to-projection watermarks, crash recovery, and mixed-version rolling-deploy compatibility.

Save each lane's output under `$AW_DIR/deep-performance/<slug>/swarm/` and synthesize a single **ranked bottleneck table** before editing production code. Skip shadow distributed state (such as external cache counters or secondary stores) whenever single-writer in-memory state plus durable primary-store group commit meets the SLA.

## Step 4: Take big architectural swings

Attack structural bottlenecks in descending order of measured impact instead of micro-tuning a slow shape:

- **Cut write amplification and round trips:** Coalesce concurrent writes behind a single-writer lock/actor into adaptive group commits (zero linger for solo requests). Sort lock targets deterministically, batch mutations into one datastore round trip with a single version check/CAS, one coalesced domain event, and per-item failure isolation. Remove redundant framework double-writes once domain idempotency owns durability, and parallelize independent read-only pre-checks.
- **Replace O(N) rebuilds with incremental state:** Maintain copy-on-write or delta-updated indexes in `O(changes)` per commit instead of full collection rescans. Move pure validation, parsing, and staging off serial locks behind an epoch or version guard.
- **Collapse fan-out work from O(consumers) to O(1):** Share one upstream stream/subscription per partition or entity per server instance. Apply committed writes directly to in-memory projections when versions/txids match so pollers skip redundant reloads. Build, encode, and serialize each snapshot or delta **once** and share immutable buffers across consumers. Cap every consumer mailbox (sliding/latest-only queue for full snapshots; dropping queue with resync for deltas) so slow consumers never stall a server instance.
- **Remove runtime allocation and serialization cliffs:** Replace reflection-heavy wrappers on hot paths with flat structs, records, or typed byte buffers. Hoist invariant lookups out of loops. Pool large scratch buffers only where profiling proves pressure, and collapse multi-pass transforms into single-pass loops or bitsets.
- **Extract a native boundary only when Step 2 justifies it:** Move the kernel out only if the current runtime still misses the SLA. Wrap it behind a narrow FFI, sidecar, or service contract with strict parity tests.

## Step 5: Prove zero-diff parity and ship a rolling-deploy-safe PR stack

Big architectural swings land safely when every layer is small, provably equivalent, and wire-compatible across rolling deploys.

1. **Gate on zero-diff parity:** Diff the optimized path against the baseline path across production-shaped snapshots, full replay corpora, and property/fuzz tests before opening PRs. Record exact counts in `$AW_DIR/deep-performance/<slug>/parity.md` (`0 diffs across N operations/records/snapshots`). If any unintended diff remains, set `status` to `parity_failed` and stop before shipping.
2. **Split into a linear PR stack:** Separate independent levers into reviewable layers (harness, incremental index, group commit, additive server contract, caller cutover, cleanup). Use **Invoke skill `split-to-prs`** when a branch holds multiple levers.
3. **Respect rolling-deploy wire and schema order:** Assume old and new binaries run side by side during every deploy. Land additive handlers, schemas, and wire formats first with removal dates on legacy paths. Roll out all instances, merge the caller cutover next, and delete legacy paths last.
4. **Lock in the win:** Commit repeatable micro- and replay benchmarks plus regression tests for concurrency, retries, unknown commit outcomes, partial failures, and backpressure. Record exact before/after vectors, parity counts, and host conditions on each PR. Write the final summary to `$AW_DIR/deep-performance/<slug>/report.md`.

## Traps to avoid

- **Mixing harness scales:** Never put isolated microbenchmark rates beside end-to-end replay rates without labeling both axes explicitly.
- **In-process load generation:** Driving load from inside the server process hides scheduler/event-loop lag and corrupts CPU and RSS measurements.
- **Premature split-brain state:** Benchmark single-writer in-memory state plus durable primary-store group commit before adding Redis or shadow counters.
- **Unbounded queues and per-consumer encoding:** Benchmark fan-out under active writes and slow consumers, not idle connections.
- **Same-wave breaking cutovers:** Never merge a new RPC/wire/schema handler and the caller cutover that requires it in the same deploy wave.
- **Unverified timing numbers:** Never report a speedup from a prototype or rewrite that has not passed a zero-diff parity check against the baseline.

## Next steps

- `/split-to-prs` — split a performance branch with multiple levers into a rolling-deploy-safe PR stack
- `/formal-verify` (`--with-planning`) — model-check concurrency invariants (single-writer leases, retries on group commits, monotonic watermarks) with TLC before shipping
- `/review` — run domain reviewers across each PR in the stack before merging
- `/canary` — watch production latency, error rate, and memory after each wave rolls out

## Result block

```bash
[ "${AW_RESULT:-0}" = 1 ] && echo "AW_RESULT=1" || echo "AW_RESULT=0"
f="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/repo-slug.sh"; [ -f "$f" ] && . "$f" 2>/dev/null; echo "AW_DIR=${AW_DIR:-}"; echo "AW_RESULT_SKILL=${AW_RESULT_SKILL:-}"; echo "AW_RESULT_FILE=${AW_RESULT_FILE:-}"
[ "${AW_RESULT:-0}" = 1 ] && [ -z "${AW_DIR:-}" ] && echo "AW_DIR is empty: source skills/_shared/repo-slug.sh, then write the result file; never skip it" || true
```

`AW_RESULT=0`: write no result file and print no `aw-result` block. `AW_RESULT=1`: write `$AW_DIR/results/deep-performance-<timestamp>.json` with the Write tool first (`date +%Y%m%d-%H%M%S`, no `mkdir` chain), along with every artifact file. Then open your final reply (the message after the last tool call) with the same JSON as a fenced `aw-result` block, before any prose and before `## Next steps`.

When the gate printed `AW_RESULT_SKILL=deep-performance`, write the result to `AW_RESULT_FILE` instead of `$AW_DIR/results/`, carrying every key from the block below. In that mode, any question for the person goes in `"waiting": "<the question, one line>"` (a non-empty string, never `null` or `""`), printed in the block, turn ended, never AskUserQuestion. See [Under Sindri](../_shared/output-contract.md#under-sindri-aw_result_skill).

Keys:
- `skill`: `deep-performance`
- `status`: `complete | parity_failed | blocked`
- `report_path`: absolute path to `report.md` (always written on `complete`; `null` only when stopped early)
- `baseline_path`: absolute path to `baseline.json`, or `null` if not written
- `parity_diffs`: integer diff count, or `null` when parity did not run
- `speedup`: one-line measured gain (e.g. `"12.4x throughput (p95 410ms -> 38ms)"`), or `"unmeasured"`
- `pr`: PR URL when opened, or `"none"` when a run opens no PR
- `artifacts`: absolute paths of all written files
- `summary`: one line describing what happened

```aw-result
{
  "skill": "deep-performance",
  "status": "complete",
  "report_path": "/home/u/.agentic-workflow/acme-api/deep-performance/checkout-burst/report.md",
  "baseline_path": "/home/u/.agentic-workflow/acme-api/deep-performance/checkout-burst/baseline.json",
  "parity_diffs": 0,
  "speedup": "12.4x throughput (p95 410ms -> 38ms)",
  "pr": "https://github.com/acme/api/pull/412",
  "artifacts": [
    "/home/u/.agentic-workflow/acme-api/deep-performance/checkout-burst/report.md",
    "/home/u/.agentic-workflow/acme-api/deep-performance/checkout-burst/baseline.json"
  ],
  "summary": "Replay harness, Rust ceiling (1.9ms), 4-lane swarm, and group-commit rewrite hit 12.4x with 0 parity diffs."
}
```

Contract: `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/output-contract.md`.
