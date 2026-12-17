# What changed since the last review
- Measure the pilot
- UI handoff
- Measure the entire cohort
- UI decision and next owner
- UI evidence at the selected version
- UI offline and accessibility
- Data · Freeze the full verification inventory
- Runtime · Enforcement
- Formal check · Bounds
# Verification engine
## Surfaces
Read map-screens.md, map-services.md and map-data.md. Use the existing Work card, its evidence and Needs You. Where a host is planned in #4912, treat it as a dependency. No Sindri MCP surface was available to this session. The hand map uses Git at 46b9eed53d. Screens compare against archived repository fixtures, not a live board.
## Counts
The three maps give reproducible source queries. No production data access. Examples are synthetic. Baselines await an opted-in sample.
## Decisions
D1 "Define that entire roadmap and how it will look in the app as a first principle."
All other designs, numbers, policies, tests and examples are agent defaults. No production changes authorized.
## Scope
Extends the proof contract in #5222. Keep its readiness decision as the sole authority. Start with fixture replay while the contract stabilizes. Start with fixture replay. Gate mutation on verified coverage. PR 1 pins the required comparisons. PR 2 first replays fixtures. This extends the review gate with per-caller assertion identity and comparable inputs. Feed the existing gate. Observe at least 30 applicable requirements and require zero false passes with no drop in verified coverage before enabling isolated mutation. Keep mutation disabled if inconclusive. Agent defaults. Pilot in jthorare/agentic-workflow with synthetic scheduling fixtures in demo. Collect four weeks of local baseline first. No baseline means no claim of improvement. The repository owner signs a versioned acceptance decision against policy, inputs, card version and repo. Record it in the ledger under authenticated human authority. Needs You opens that decision. Session text never authorizes an effect. Proposed for owner review. Acceptance criteria live in tdd.html.
## TDD notes
Derive required checks from impact and approved scope before executing. Compare outputs from old and new callers on identical seeds. Mutate the relevant guard in an isolated copy. A surviving required mutant, flaky fixture or untested caller leaves the requirement open. PR 1 owns contracts, PR 2 execution and PR 3 the app. End with performance and bug sweeps.
## Tracker
Proposed project in jthorare/agentic-workflow. File only after cross-review.
