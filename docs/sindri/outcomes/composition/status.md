# What changed since the last review
- Measure the pilot
- UI handoff
- Measure the entire cohort
- UI decision and next owner
- UI evidence at the selected version
- UI offline and accessibility
- Data · Reserve nested work before dispatch
- Runtime · Enforcement
- Formal check · Bounds
# Workflow composition
## Surfaces
Read map-screens.md, map-services.md and map-data.md. Use the existing Work card, its evidence and Needs You. Where a host is planned in #4912, treat it as a dependency. No Sindri MCP surface was available to this session. The hand map uses Git at 46b9eed53d. Screens compare against archived repository fixtures, not a live board.
## Counts
The three maps give reproducible source queries. No production data access. Examples are synthetic. Baselines await an opted-in sample.
## Decisions
D1 "Define that entire roadmap and how it will look in the app as a first principle."
All other designs, numbers, policies, tests and examples are agent defaults. No production changes authorized.
## Scope
Consumes #5248 bindings, #5251 decisions and #5252 continuation. Reuse the existing bug-fix-orchestrator as one block. Show its internal phases as explanations. #4964 owns push permission. Offer a read-only preview first. Require explicit consent for execution. Start with compile and preview of one bug-fix block. Disable execution, child calls and publishing. Record plan.routing_corrected on an owner edit to the selected route, keyed by intent and version. Replay prior rejections and reruns from baseline. A rerun alone proves no routing error. Before runtime require correction savings, no drop in valid completions and tested #5248, #5251, #5252 and #4964 contracts. Store plan consent as a signed ledger decision distinct from push permission. Agent defaults. Pilot in jthorare/agentic-workflow with synthetic scheduling fixtures in demo. Collect four weeks of local baseline first. No baseline means no claim of improvement. The repository owner signs a versioned acceptance decision against policy, inputs, card version and repo. Record it in the ledger under authenticated human authority. Needs You opens that decision. Session text never authorizes an effect. Proposed for owner review. Acceptance criteria live in tdd.html.
## TDD notes
Allow the model to propose known blocks and edges. Compile them against pinned types, branch outcomes, permissions, bounds and budget. Render the preview from the compiled plan. Reject unknowns before launch. PR 1 owns contracts, PR 2 execution and PR 3 the app. End with performance and bug sweeps.
## Tracker
Proposed project in jthorare/agentic-workflow. File only after cross-review.
