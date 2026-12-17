# What changed since the last review
- Measure the pilot
- UI handoff
- Measure the entire cohort
- UI decision and next owner
- UI evidence at the selected version
- UI offline and accessibility
- Data · Authenticate and revise measurement windows
- Runtime · Enforcement
- Formal check · Bounds
# Production feedback
## Surfaces
Read map-screens.md, map-services.md and map-data.md. Use the existing Work card, its evidence and Needs You. Where a host is planned in #4912, treat it as a dependency. No Sindri MCP surface was available to this session. The hand map uses Git at 46b9eed53d. Screens compare against archived repository fixtures, not a live board.
## Counts
The three maps give reproducible source queries. No production data access. Examples are synthetic. Baselines await an opted-in sample.
## Decisions
D1 "Define that entire roadmap and how it will look in the app as a first principle."
All other designs, numbers, policies, tests and examples are agent defaults. No production changes authorized.
## Scope
Reuse #5222 release receipts. Later opt-in work may route sanitized incidents to investigation, open a prevention proposal and propose retiring a flag. Each needs a separate decision. Keep production access read-only. Require a release owner to set thresholds. The repository owner acts as release owner and pins cohort, guardrail and window. Replay one local OpenTelemetry fixture with lost_write events and qualifying edit IDs. Live use requires a separately approved read-only source. Require 30 distinct edits over 24 hours. At expiry surface one decision. After 48 hours without a decision leave it unknown and suppress repeat prompts. No automatic incident routing, flag change or feedback export. Agent defaults. Pilot in jthorare/agentic-workflow with synthetic scheduling fixtures in demo. Collect four weeks of local baseline first. No baseline means no claim of improvement. The repository owner signs a versioned acceptance decision against policy, inputs, card version and repo. Record it in the ledger under authenticated human authority. Needs You opens that decision. Session text never authorizes an effect. Proposed for owner review. Acceptance criteria live in tdd.html.
## TDD notes
Pin a success predicate, guardrails, cohort, minimum sample, time window and owner before release. In this example require 30 distinct qualified edits across a full 24 hours and zero lost fields. Any confirmed loss overrides the sample floor. PR 1 owns contracts, PR 2 execution and PR 3 the app. End with performance and bug sweeps.
## Tracker
Proposed project in jthorare/agentic-workflow. File only after cross-review.
