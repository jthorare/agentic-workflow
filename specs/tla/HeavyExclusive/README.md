models: scripts/heavy.sh src/Sindri/Aw.Sindri.Infrastructure/Locks/
# HeavyExclusive

- **Models:** the barrier `heavy-exclusive.lock`, which keeps heavy jobs away while a benchmark is measured. A job takes a slot with `mkdir`. A benchmark takes the barrier with `mkdir`, waits until no job holds a slot, and measures.
- **Invariants:**
  - `NoJobWhileMeasuring`: no job runs while a benchmark is measured.
  - `OneBenchmarkAtATime`: two benchmarks are never measured together.
  - `TypeOK` is the shape.
- **Property:** `EveryJobEnds` (`Liveness.cfg`): every job gets its turn, also after a benchmark died with the barrier up.
- **Fairness:** strong fairness on a job's look and start, because a benchmark can raise the barrier again. Weak fairness on the rest. A benchmark and a kill are never forced.
- **Bounds:** 2 jobs and 2 benchmarks.
- **Witnesses:** three designs that must fail, each with one guard off, and the reachability check `NeverMeasures`.
  - `LookOnlyBeforeTake` is the race that the first design had: a job looks, the benchmark raises the barrier and finds no slot held, then the job takes its slot. So a job looks again after its `mkdir`.
- **Not modelled:** a job with `AW_HEAVY_PRIORITY=meta`, which passes the barrier on purpose, a light job that compiles nothing and takes no slot, and an older copy of `heavy.sh`, which doesn't know the barrier.
- **Run:** `scripts/tlc-check.sh --witnesses specs/tla/HeavyExclusive`
