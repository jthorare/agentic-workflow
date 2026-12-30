# Parallel Swarm Research Briefs

Dispatch these four read-only subagents in parallel during Step 3 before designing or writing production code. Replace every bracketed placeholder with the concrete workload, target SLA, runtime/datastore stack, and entry-point files gathered in Steps 1–2.

## 1. Industry high-burst patterns

```text
Research how high-scale production systems handle [WORKLOAD: e.g. bursty stateful writes with strict invariants and live subscriber fan-out] at [TARGET SLA: e.g. 500+ ops/s sustained, p95 < 150ms, thousands of live consumers] on a [RUNTIME / DATASTORE STACK].

Compare proven architectures from financial exchanges, ticketing/flash-sale engines, inventory ledgers, stream processors, and realtime collaboration servers:
1. Single-writer / actor serialization + adaptive group commit vs distributed locks vs optimistic concurrency control (CAS / MVCC).
2. Admission control and backpressure (bounded queues, token buckets, load shedding, client retry and jitter behavior).
3. Fan-out and read-path topologies (per-instance upstream multiplexing, delta vs snapshot framing, encode-once buffer sharing, slow-consumer eviction and resync).
4. In-process incremental state vs external cache layers: where shadow state introduces split-brain hazards and when it is unnecessary.

Return concrete trade-offs, failure modes, and which architecture fits [PRIMARY DATASTORE] without adding split-brain state.
```

## 2. Storage and commit physics

```text
Analyze the persistence and I/O write/read path on [DATASTORE: e.g. Postgres, MySQL, SQLite, DynamoDB, MongoDB, Kafka, embedded KV, object store] for [ENTRY FILES / TABLES / COLLECTIONS / TOPICS] under [TARGET RATE] concurrent operations.

Cover:
1. Contention and lock/partition ordering (row vs key vs table vs shard/partition locks, hot keys, deadlocks, deterministic ordering).
2. Durability and commit amortization (WAL/journal/fsync cost per commit, adaptive group commit with zero solo linger, bulk batched statements/APIs, single version CAS).
3. Write amplification: secondary indexes, triggers, CDC/outbox/audit rows, compaction overhead, and framework/queue/cluster persistence tables vs domain idempotency records.
4. Batch/transaction sizing limits, lock-hold duration, and per-item partial-failure isolation inside a coalesced batch.

Return ranked bottlenecks and the exact batched query/write shape that minimizes round trips per commit without weakening durability guarantees.
```

## 3. Codebase hot-path forensics

```text
Trace the exact end-to-end execution path for [ENDPOINT / RPC / JOB / HANDLER / KERNEL] starting at [ENTRY FILE:LINE].

List every step in execution order with exact file:line citations:
1. Every datastore, cache, filesystem, or network I/O call (primary vs replica, serial vs parallel, N+1 loops, duplicate reads across layers).
2. Every lock, mutex, semaphore, actor mailbox, channel, queue, and serialization/deserialization/schema-validation boundary.
3. Every O(N) rebuild, rescan, sort, deep clone, reflection pass, or per-consumer allocation on the write, read, and fan-out paths.
4. Every concrete opportunity to move pure work off a serial critical section, coalesce concurrent operations, cache immutable encoded frames, or collapse multi-pass transforms into one pass.

Do not propose vague ideas; cite exact functions, data structures, and line numbers.
```

## 4. Invariant and rolling-deploy audit

```text
Audit every correctness invariant on [FEATURE / SERVICE / WRITE PATH] that an aggressive optimization (incremental indexes, adaptive group commit, bypassed framework persistence wrappers, direct in-memory projection apply, bounded consumer mailboxes, or a native FFI/service boundary) could violate.

Check:
1. Domain invariants (caps, minimums, uniqueness, overlaps, holds, ordering guarantees, partial-batch failure isolation).
2. Idempotency and retries (duplicate request/idempotency keys, expired deadlines, unknown commit outcomes after network/process crash, in-flight deduplication).
3. Consistency between writer and read projections/caches (watermarks, monotonic versions/cursors, out-of-order delivery, crash recovery and rebuild from durable state).
4. Rolling-deploy wire, schema, and behavioral compatibility (mixed old/new binaries running together; which additive server/schema changes must deploy before callers switch over and before legacy paths are removed).

Return a concrete checklist of invariants, the failure mode if each is violated, and the parity/regression tests required to prove each one holds.
```
